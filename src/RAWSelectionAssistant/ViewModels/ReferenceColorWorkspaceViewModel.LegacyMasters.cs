using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;

namespace RAWSelectionAssistant.ViewModels;

// A source hash alone cannot identify the pixels of a decoder that is not deterministic.
// This witness is local to the editing session. It contains no paths or pixel arrays.
internal sealed record LegacyDecodeWitness(string Source, int Width, int Height, ushort Orientation,
    string Precision, string ColorSpace, string PixelHash)
{
    public static LegacyDecodeWitness Capture(FrozenRawMaster master, CancellationToken token)
    {
        var image = master.Image;
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var remaining = MemoryMarshal.AsBytes(image.Rgb32.Span);
        while (!remaining.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            int take = Math.Min(remaining.Length, 1 << 20);
            digest.AppendData(remaining[..take]);
            remaining = remaining[take..];
        }
        return new(master.SourceSha256, image.Width, image.Height, image.Orientation,
            image.SourceBitDepth, image.WorkingColorSpace, Convert.ToHexString(digest.GetHashAndReset()));
    }
}

public sealed partial class ReferenceColorWorkspaceViewModel
{
    internal long LegacyMasterBudgetBytes { get; init; } = ProfessionalRawResourcePolicy.MasterBudgetBytes;
    private long _legacyUse;

    private long LegacyRetentionLimit()
    {
        var info = GC.GetGCMemoryInfo();
        var target = StudioGlobalResources.RetentionTarget(info.TotalAvailableMemoryBytes,
            info.MemoryLoadBytes, info.HighMemoryLoadThresholdBytes);
        return Math.Min(LegacyMasterBudgetBytes, target / 4);
    }

    // Only the item's strong reference is retired. A thumbnail, the editor, an export or
    // a transaction may still be reading that exact immutable buffer. Never Dispose it here.
    private void TrimLegacyMasters(ReferenceTargetItem? incoming = null, long incomingBytes = 0)
    {
        long budget = LegacyRetentionLimit() - incomingBytes;
        var held = Targets.Where(t => t.RawMaster is not null).ToArray();
        foreach (var t in held) budget -= t.RawMaster!.Image.PixelCount * 12L;
        if (budget >= 0) return;
        foreach (var item in held.OrderBy(t => t.LegacyLastUse))
        {
            if (ReferenceEquals(item, ActiveTarget) || ReferenceEquals(item, incoming) || item.RawMaster is not {} master) continue;
            item.RawMaster = null;
            StudioPreviewDiagnostics.Mark("LegacyMasterEvicted");
            budget += master.Image.PixelCount * 12L;
            if (budget >= 0) break;
        }
    }

    private static void VerifyLegacySource(ReferenceTargetItem item, FrozenRawMaster master)
    {
        if (!string.Equals(Path.GetFullPath(item.Path), master.SourcePath, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(item.ObservedSourceHash, master.SourceSha256, StringComparison.OrdinalIgnoreCase) ||
            (item.SourceHash is {} saved && !string.Equals(saved, master.SourceSha256, StringComparison.OrdinalIgnoreCase)))
            throw StudioFailureException.SourceChanged("RAW 来源已变化，保留原来的照片和调整。");
    }

    private static void CheckLegacyPixels(ReferenceTargetItem target, LegacyDecodeWitness witness)
    {
        if (target.LegacyWitness is {} prior && prior != witness)
            throw StudioFailureException.SourceChanged("重新解码的 RAW 像素与本次会话不符，已停止处理。");
    }

    private FrozenRawMaster RememberLegacyMaster(ReferenceTargetItem target, FrozenRawMaster master,
        LegacyDecodeWitness witness)
    {
        VerifyLegacySource(target, master);
        CheckLegacyPixels(target, witness);
        TrimLegacyMasters(target, master.Image.PixelCount * 12L);
        target.RawMaster = master;
        target.LegacyWitness = witness;
        target.LegacyLastUse = ++_legacyUse;
        return master;
    }

    // Call only after ValidateTargetIdentityAsync. Use the same gate as prediction and
    // recheck the item after waiting so a concurrent activation/export can share its result.
    private async Task<FrozenRawMaster> DecodeLegacyForegroundAsync(ReferenceTargetItem target, CancellationToken token)
    {
        var identity = (target.Path, target.LibraryId, target.AssetId, target.ObservedSourceHash);
        await ProfessionalRawResourcePolicy.HeavyWork.WaitAsync(token);
        FrozenRawMaster? decoded = null;
        try
        {
            void EnsureCurrent()
            {
                token.ThrowIfCancellationRequested();
                if (_disposed || !Targets.Contains(target) ||
                    identity != (target.Path, target.LibraryId, target.AssetId, target.ObservedSourceHash))
                    throw new OperationCanceledException("RAW 目标已切换。", token);
            }
            EnsureCurrent();
            if (target.RawMaster is {} hit)
            {
                VerifyLegacySource(target, hit);
                target.LegacyLastUse = ++_legacyUse;
                return hit;
            }
            using var timing = StudioPreviewDiagnostics.Measure("ForegroundRawDecode");
            var size = await Task.Run(() => Core.Services.RawToJpeg.RawFileInspection.TryGetVisibleSize(identity.Path), token);
            EnsureCurrent();
            // Same raster estimate as the existing native RAW viewing budget, plus
            // the upright float buffer. Active input remains protected until commit.
            long pixels = size is { Width: > 0, Height: > 0 } s ? (long)s.Width * s.Height : 0;
            if (pixels > StudioGlobalResources.TotalLimit / 12)
                throw new StudioBudgetException(pixels > long.MaxValue / 12 ? long.MaxValue : pixels * 12, StudioGlobalResources.TotalLimit);
            if (pixels > 0) TrimLegacyMasters(target, pixels * 12);
            var peak = pixels > 0 ? checked(pixels * 40 + (64L << 20)) : StudioGlobalResources.MasterLimit;
            LegacyDecodeWitness witness;
            using (StudioGlobalResources.ReserveWork(peak))
            {
                decoded = await DecodeStudioRawAsync(identity.Path, token);
                witness = await Task.Run(() => LegacyDecodeWitness.Capture(decoded, token), token);
            }
            EnsureCurrent();
            var result = RememberLegacyMaster(target, decoded, witness);
            decoded = null;
            return result;
        }
        finally
        {
            decoded?.Image.Dispose();
            ProfessionalRawResourcePolicy.HeavyWork.Release();
        }
    }
}
