using System.Diagnostics;
using System.IO;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Services;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class ReferenceColorWorkspaceViewModel
{
    // One speculative master, only for a neighbour already verified by a completed session
    // transaction. Camera thumbnails remain browsing aids and never enter the editor.
    private sealed class NeighborRequest(ReferenceTargetItem item, string hash)
    {
        public readonly ReferenceTargetItem Target = item;
        public readonly string Path = item.Path;
        public readonly Guid? Asset = item.AssetId, Library = item.LibraryId;
        public readonly CancellationTokenSource Stop = new();
        public Task Work = Task.CompletedTask;
        public FrozenRawMaster? Master;
        public LegacyDecodeWitness? Witness;
        public IDisposable? Charge;
        public bool Matches(ReferenceTargetItem target) => ReferenceEquals(Target, target) &&
            target.Path == Path && target.AssetId == Asset && target.LibraryId == Library && target.RawDefinition is null &&
            string.Equals(hash, target.ObservedSourceHash, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(hash, target.SourceHash, StringComparison.OrdinalIgnoreCase);
        public bool Verified(FrozenRawMaster master) => StringComparer.OrdinalIgnoreCase.Equals(master.SourceSha256,hash);
    }

    private NeighborRequest? _restoredNeighbor;
    private bool _navigationPaused;
    internal Task NeighborPreparation { get; private set; } = Task.CompletedTask;

    internal bool HasPreparedNeighbor(ReferenceTargetItem item) =>
        _restoredNeighbor is { Master: not null } request && request.Matches(item);

    private void RetireNeighbor()
    {
        var request = _restoredNeighbor;
        _restoredNeighbor = null;
        if (request is null) return;
        if (!request.Work.IsCompleted) request.Stop.Cancel();
        request.Master?.Image.Dispose();
        request.Master = null;
        request.Charge?.Dispose();
        request.Charge = null;
    }

    private void PredictRestoredNeighbor(ReferenceTargetItem current)
    {
        if (_disposed || _navigationPaused || _skipSessionPreparation || !current.RestoredSession ||
            current.RawDefinition is not null || current.RawMaster is null || VisibleTargets.Count < 2) return;
        var index = VisibleTargets.IndexOf(current);
        if (index < 0) return;
        var next = index + _navigationDirection;
        if (next < 0 || next >= VisibleTargets.Count) next = index - _navigationDirection;
        var item = VisibleTargets[next];
        if (_restoredNeighbor?.Matches(item) == true) return;
        RetireNeighbor();
        if (!item.RestoredSession || item.RawDefinition is not null || item.RawMaster is not null ||
            !RawMatchTiff16ProductPipeline.IsRaw(item.Path) || item.SourceHash is not {Length:64} hash ||
            !string.Equals(hash, item.ObservedSourceHash, StringComparison.OrdinalIgnoreCase)) return;
        long held = Targets.Sum(t => (t.RawMaster?.Image.PixelCount ?? 0) * 12L);
        if (held >= LegacyRetentionLimit()) return;
        var request = new NeighborRequest(item,hash);
        _restoredNeighbor = request;
        NeighborPreparation = request.Work = PrepareNeighborAsync(request,held);
    }

    private async Task PrepareNeighborAsync(NeighborRequest request, long held)
    {
        var token = request.Stop.Token;
        FrozenRawMaster? candidate = null;
        try
        {
            // Never delay an active load or speculate on an unknown raster size. The native
            // decoder also holds RGB48, sensor and processing buffers during development.
            if (!ProfessionalRawResourcePolicy.HeavyWork.Wait(0)) return;
            try
            {
                var size = await Task.Run(() => RawFileInspection.TryGetVisibleSize(request.Path),token);
                token.ThrowIfCancellationRequested();
                if (size is not { Width: >0, Height: >0 } s) return;
                var pixels = checked((long)s.Width * s.Height);
                var bytes = checked(pixels * 12);
                var peak = checked(pixels * 40 + (64L << 20));
                var memory = GC.GetGCMemoryInfo();
                var budget = StudioGlobalResources.RetentionTarget(memory.TotalAvailableMemoryBytes,
                    memory.MemoryLoadBytes,memory.HighMemoryLoadThresholdBytes);
                using var process = Process.GetCurrentProcess();
                if (held + bytes > LegacyRetentionLimit() || peak > budget - StudioGlobalResources.AccountedBytes ||
                    peak > StudioGlobalResources.TotalLimit - Math.Max(process.PrivateMemorySize64,process.WorkingSet64)) return;
                using var timing = StudioPreviewDiagnostics.Measure("RestoredNeighborDecode");
                using (StudioGlobalResources.ReserveWork(peak))
                    candidate = await DecodeStudioRawAsync(request.Path,token);
                token.ThrowIfCancellationRequested();
                if (!ReferenceEquals(request,_restoredNeighbor) || !request.Matches(request.Target) || _disposed ||
                    !Targets.Contains(request.Target) || request.Target.RawMaster is not null || !request.Verified(candidate) ||
                    candidate.Image.PixelCount > pixels) return;
                using var lifetime = StudioGlobalResources.RetainBuffer(candidate.Image, candidate.Image.PixelCount * 12L);
                // Finish reading the master before allowing cancellation to dispose it. Only
                // this immutable source proxy can enter the existing bounded navigation LRU.
                await LoadRawNavigationPreviewAsync(candidate, CancellationToken.None);
                token.ThrowIfCancellationRequested();
                if (!ReferenceEquals(request,_restoredNeighbor) || !request.Matches(request.Target) ||
                    !Targets.Contains(request.Target) || request.Target.RawMaster is not null || _disposed) return;
                var witness = await Task.Run(() => LegacyDecodeWitness.Capture(candidate, token), token);
                token.ThrowIfCancellationRequested();
                if (!ReferenceEquals(request,_restoredNeighbor) || !request.Matches(request.Target) || _disposed ||
                    !Targets.Contains(request.Target) || request.Target.RawMaster is not null ||
                    (request.Target.LegacyWitness is {} prior && prior != witness) ||
                    Targets.Sum(t => (t.RawMaster?.Image.PixelCount ?? 0) * 12L) + bytes > LegacyRetentionLimit()) return;
                request.Witness = witness;
                request.Charge = StudioGlobalResources.RetainBuffer(candidate.Image,candidate.Image.PixelCount * 12L);
                request.Master = candidate;
                candidate = null;
            }
            finally { ProfessionalRawResourcePolicy.HeavyWork.Release(); }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or
            OperationCanceledException or NotSupportedException or ArgumentException or OverflowException or InvalidDataException)
        {
            // Foreground activation is authoritative and can surface a normal read error.
            StudioPreviewDiagnostics.Mark("RestoredNeighborSkipped");
        }
        finally
        {
            candidate?.Image.Dispose();
            if (ReferenceEquals(request,_restoredNeighbor) && request.Master is null) _restoredNeighbor = null;
            request.Stop.Dispose();
        }
    }

    private async Task<FrozenRawMaster> ActivateLegacyMasterAsync(ReferenceTargetItem target,CancellationToken token)
    {
        if (target.RawMaster is {} existing)
        {
            VerifyLegacySource(target, existing);
            target.LegacyLastUse = ++_legacyUse;
            return existing;
        }
        if (_restoredNeighbor is {} request && request.Matches(target))
        {
            // A navigation change cancels only this waiter. Repeated A/B requests join
            // the same decode, with no late publication to the now-active editor.
            await request.Work.WaitAsync(token);
            token.ThrowIfCancellationRequested();
            if (ReferenceEquals(request,_restoredNeighbor) && request.Matches(target) && !_disposed &&
                Targets.Contains(target) && request.Master is {} ready && request.Witness is {} witness)
            {
                RememberLegacyMaster(target, ready, witness);
                request.Master = null;
                RetireNeighbor();
                StudioPreviewDiagnostics.Mark("RestoredNeighborHit");
                return ready;
            }
        }
        else if (_restoredNeighbor is not null) RetireNeighbor();
        return await DecodeLegacyForegroundAsync(target, token);
    }
}
