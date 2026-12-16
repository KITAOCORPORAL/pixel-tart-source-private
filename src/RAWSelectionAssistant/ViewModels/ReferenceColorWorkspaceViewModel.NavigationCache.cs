using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class ReferenceColorWorkspaceViewModel
{
    // Requested navigation is independent from the image that has finished loading.
    private ReferenceTargetItem? _requestedTarget;
    private sealed record NavigationPreview(Guid Generation, HighBitDepthImageBuffer Pixels, BitmapSource Image)
    {
        public long Bytes => (long)Pixels.Width * Pixels.Height * 12 +
            ((long)Image.PixelWidth * Image.Format.BitsPerPixel + 7) / 8 * Image.PixelHeight;
    }
    private readonly LinkedList<NavigationPreview> _navigationPreviews = new();
    private readonly Dictionary<Guid, Task<NavigationPreview>> _navigationWork = new();
    private readonly CancellationTokenSource _navigationLifetime = new();
    public long NavigationPreviewHits { get; private set; }
    public long NavigationPreviewMisses { get; private set; }
    public long NavigationPreviewBytes => _navigationPreviews.Sum(x => x.Bytes);

    private async Task<(HighBitDepthImageBuffer Pixels, BitmapSource Image)> LoadRawNavigationPreviewAsync(FrozenRawMaster master, CancellationToken token)
    {
        using var timing = StudioPreviewDiagnostics.Measure("RawNavigationCache");
        foreach (var completed in _navigationWork.Where(x => x.Value.IsCompleted).Select(x => x.Key).ToArray()) _navigationWork.Remove(completed);
        var node = _navigationPreviews.First;
        while (node is not null)
        {
            var next = node.Next;
            if (node.Value.Generation == master.DecodeGenerationId)
            {
                NavigationPreviewHits++;
                _navigationPreviews.Remove(node); _navigationPreviews.AddFirst(node);
                return (node.Value.Pixels, node.Value.Image);
            }
            node = next;
        }
        if (!_navigationWork.ContainsKey(master.DecodeGenerationId) && _navigationWork.Count >= 2)
        {
            await Task.WhenAny(_navigationWork.Values).WaitAsync(token);
            token.ThrowIfCancellationRequested();
            return await LoadRawNavigationPreviewAsync(master, token);
        }
        if (!_navigationWork.TryGetValue(master.DecodeGenerationId, out var work))
        {
            NavigationPreviewMisses++;
            work = BuildNavigationPreviewAsync(master);
            _navigationWork[master.DecodeGenerationId] = work;
            _ = work.ContinueWith(failed => { _ = failed.Exception; }, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
        }
        // Selection cancels this waiter, not a useful shared immutable proxy. Publication
        // to the editor still requires the activation generation and its cancellation token.
        var preview = await work.WaitAsync(token);
        return (preview.Pixels, preview.Image);
    }
    private async Task<NavigationPreview> BuildNavigationPreviewAsync(FrozenRawMaster master)
    {
        var token = _navigationLifetime.Token;
        try
        {
            using var charge = StudioGlobalResources.RetainBuffer(master.Image, master.Image.PixelCount * 12L);
            var preview = await Task.Run(() =>
            {
                using var work = StudioPreviewDiagnostics.Measure("RawProxyAndBitmap");
                token.ThrowIfCancellationRequested();
                var pixels = _rawPipeline.PreviewMaster(master.Image, token: token);
                var bitmap = RawDisplayBitmapAdapter.ToBitmap(pixels.ToVisualRgb24(token));
                token.ThrowIfCancellationRequested();
                return new NavigationPreview(master.DecodeGenerationId, pixels, bitmap);
            }, token);
            token.ThrowIfCancellationRequested();
            if (_disposed) throw new OperationCanceledException(token);
            _navigationPreviews.AddFirst(preview);
            var info = GC.GetGCMemoryInfo();
            var budget = info.HighMemoryLoadThresholdBytes > 0 && info.MemoryLoadBytes > info.HighMemoryLoadThresholdBytes * .85
                ? 24L * 1024 * 1024 : 64L * 1024 * 1024;
            while (_navigationPreviews.Count > 3 || NavigationPreviewBytes > budget)
                _navigationPreviews.RemoveLast();
            return preview;
        }
        finally { _navigationWork.Remove(master.DecodeGenerationId); }
    }
    private int _navigationDirection = 1;
    private void PrefetchNavigationNeighbor(ReferenceTargetItem current)
    {
        if (_disposed || _navigationWork.Count != 0) return;
        var index = VisibleTargets.IndexOf(current);
        if (index < 0 || VisibleTargets.Count < 2) return;
        var next = index + _navigationDirection;
        if (next < 0 || next >= VisibleTargets.Count) next = index - _navigationDirection;
        // Prediction may reuse an already decoded session master only. It never decodes
        // another RAW or hashes/reads an unseen source, and never publishes to the editor.
        if (VisibleTargets[next].RawMaster is not { } master || _navigationPreviews.Any(x => x.Generation == master.DecodeGenerationId)) return;
        _ = Warm();
        async Task Warm()
        {
            try { await LoadRawNavigationPreviewAsync(master, _navigationLifetime.Token); }
            catch (Exception error) when (error is OperationCanceledException or IOException or InvalidOperationException or ArgumentException) { }
        }
    }
    private void ClearNavigationPreviews() { _requestedTarget = null; _navigationLifetime.Cancel(); _navigationWork.Clear(); _navigationPreviews.Clear(); }
}
