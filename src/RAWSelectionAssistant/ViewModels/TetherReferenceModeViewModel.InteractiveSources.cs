using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class TetherReferenceModeViewModel
{
    private sealed record InteractiveSource(BitmapSource Source, HighBitDepthImageBuffer? RawSource,
        HighBitDepthImageBuffer? RawProxy, BitmapSource Proxy)
    {
        public long Bytes => (RawProxy is null ? 0 : (long)RawProxy.Width * RawProxy.Height * 12) +
            ((long)Proxy.PixelWidth * Proxy.Format.BitsPerPixel + 7) / 8 * Proxy.PixelHeight;
    }
    private readonly LinkedList<InteractiveSource> _interactiveSources = new();
    private async Task<(HighBitDepthImageBuffer? Raw, BitmapSource? Image)> PrepareInteractiveSourceAsync(
        BitmapSource? source, HighBitDepthImageBuffer? raw, CancellationToken token)
    {
        if (source is null) return (null, null);
        using var timing = StudioPreviewDiagnostics.Measure("InteractiveSourceCache");
        var cached = _interactiveSources.FirstOrDefault(x => ReferenceEquals(x.Source, source) && ReferenceEquals(x.RawSource, raw));
        if (cached is not null)
        {
            _interactiveSources.Remove(cached); _interactiveSources.AddFirst(cached);
            return (cached.RawProxy, cached.Proxy);
        }
        var prepared = await Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            var proxy = raw is null ? null : new RawMatchTiff16ProductPipeline(new RAWSelectionAssistant.Core.Services.RawToJpeg.LibRawDecoder()).PreviewMaster(raw, 800, token);
            var image = CreateInteractiveProxy(source, 800);
            token.ThrowIfCancellationRequested();
            return new InteractiveSource(source, raw, proxy, image);
        }, token);
        token.ThrowIfCancellationRequested();
        _lifetime.Token.ThrowIfCancellationRequested();
        _interactiveSources.AddFirst(prepared);
        while (_interactiveSources.Count > 3 || _interactiveSources.Sum(x => x.Bytes) > 24L * 1024 * 1024)
            _interactiveSources.RemoveLast();
        return (prepared.RawProxy, prepared.Proxy);
    }
    private void ClearInteractiveSources() => _interactiveSources.Clear();
}
