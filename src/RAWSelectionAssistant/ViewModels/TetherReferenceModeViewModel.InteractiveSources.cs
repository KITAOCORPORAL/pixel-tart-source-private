using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class TetherReferenceModeViewModel
{
    private sealed class InteractiveSource
    {
        // Identity keys never own full-size inputs. A small input can itself be the
        // output: retain that alias weakly too, but still include its cost below.
        public readonly WeakReference<BitmapSource> Source;
        public readonly WeakReference<HighBitDepthImageBuffer>? RawSource;
        private readonly BitmapSource? ownedImage;
        private readonly WeakReference<BitmapSource>? imageAlias;
        private readonly HighBitDepthImageBuffer? ownedRaw;
        private readonly WeakReference<HighBitDepthImageBuffer>? rawAlias;
        public long Bytes { get; }

        public InteractiveSource(BitmapSource source, HighBitDepthImageBuffer? raw,
            HighBitDepthImageBuffer? rawProxy, BitmapSource image)
        {
            Source = new(source);
            RawSource = raw is null ? null : new(raw);
            if (ReferenceEquals(image, source)) imageAlias = new(image);
            else ownedImage = image;
            if (rawProxy is not null)
            {
                if (ReferenceEquals(rawProxy, raw)) rawAlias = new(rawProxy);
                else ownedRaw = rawProxy;
            }
            Bytes = (rawProxy is null ? 0 : (long)rawProxy.Width * rawProxy.Height * 12) +
                ((long)image.PixelWidth * image.Format.BitsPerPixel + 7) / 8 * image.PixelHeight;
        }

        public bool IsAlive => Source.TryGetTarget(out _) &&
            (RawSource is null || RawSource.TryGetTarget(out _));

        public bool Matches(BitmapSource source, HighBitDepthImageBuffer? raw) =>
            Source.TryGetTarget(out var existing) && ReferenceEquals(existing, source) &&
            (RawSource is null ? raw is null : RawSource.TryGetTarget(out var existingRaw) && ReferenceEquals(existingRaw, raw));

        public bool TryRead(out HighBitDepthImageBuffer? raw, out BitmapSource? image)
        {
            raw = ownedRaw;
            image = ownedImage;
            if (rawAlias is not null && !rawAlias.TryGetTarget(out raw)) return false;
            if (imageAlias is not null && !imageAlias.TryGetTarget(out image)) return false;
            return image is not null;
        }
    }

    private readonly object _interactiveSourceGate = new();
    private readonly LinkedList<InteractiveSource> _interactiveSources = new();
    private long _interactiveSourceEpoch;

    private void PruneInteractiveSources()
    {
        for (var node = _interactiveSources.First; node is not null;)
        {
            var next = node.Next;
            if (!node.Value.IsAlive) _interactiveSources.Remove(node);
            node = next;
        }
    }

    private InteractiveSource? FindInteractiveSource(BitmapSource source, HighBitDepthImageBuffer? raw)
    {
        var node = _interactiveSources.First;
        while (node is not null)
        {
            if (node.Value.Matches(source, raw) && node.Value.TryRead(out _, out _))
            {
                _interactiveSources.Remove(node); _interactiveSources.AddFirst(node);
                return node.Value;
            }
            node = node.Next;
        }
        return null;
    }

    private async Task<(HighBitDepthImageBuffer? Raw, BitmapSource? Image)> PrepareInteractiveSourceAsync(
        BitmapSource? source, HighBitDepthImageBuffer? raw, CancellationToken token)
    {
        using var timing = StudioPreviewDiagnostics.Measure("InteractiveSourceCache");
        long epoch;
        lock (_interactiveSourceGate)
        {
            PruneInteractiveSources();
            if (source is null) return (null, null);
            token.ThrowIfCancellationRequested();
            if (FindInteractiveSource(source, raw) is { } cached && cached.TryRead(out var pixels, out var image))
                return (pixels, image);
            epoch = _interactiveSourceEpoch;
        }
        var lifetime = _lifetime.Token;
        var prepared = await Task.Run(() =>
        {
            token.ThrowIfCancellationRequested(); lifetime.ThrowIfCancellationRequested();
            var proxy = raw is null ? null : new RawMatchTiff16ProductPipeline(new RAWSelectionAssistant.Core.Services.RawToJpeg.LibRawDecoder()).PreviewMaster(raw, 800, token);
            var image = CreateInteractiveProxy(source, 800);
            if (!ReferenceEquals(image, source))
            {
                // Freeze alone leaves TransformedBitmap.Source owning the full raster.
                // Materialize the exact existing transformed pixels, preserving format,
                // palette, alpha and DPI, without changing sampling or colour processing.
                var stride = checked((image.PixelWidth * image.Format.BitsPerPixel + 7) / 8);
                var bytes = new byte[checked(stride * image.PixelHeight)];
                image.CopyPixels(bytes, stride, 0);
                image = BitmapSource.Create(image.PixelWidth, image.PixelHeight, image.DpiX, image.DpiY,
                    image.Format, image.Palette, bytes, stride);
                image.Freeze();
            }
            token.ThrowIfCancellationRequested(); lifetime.ThrowIfCancellationRequested();
            return (Raw: proxy, Image: image);
        }, token);
        token.ThrowIfCancellationRequested(); lifetime.ThrowIfCancellationRequested();
        lock (_interactiveSourceGate)
        {
            if (epoch != _interactiveSourceEpoch) throw new OperationCanceledException("Interactive source cache retired", token);
            PruneInteractiveSources();
            // Another waiter may have finished the same immutable preparation while
            // this one ran. Reuse its exact output and insert only one identity pair.
            if (FindInteractiveSource(source, raw) is { } cached && cached.TryRead(out var pixels, out var image))
            {
                if (prepared.Raw is not null && !ReferenceEquals(prepared.Raw, raw) && !ReferenceEquals(prepared.Raw, pixels)) prepared.Raw.Dispose();
                return (pixels, image);
            }
            _interactiveSources.AddFirst(new InteractiveSource(source, raw, prepared.Raw, prepared.Image));
            while (_interactiveSources.Count > 3 || _interactiveSources.Sum(x => x.Bytes) > 24L * 1024 * 1024)
                _interactiveSources.RemoveLast();
        }
        return prepared;
    }

    private void ClearInteractiveSources()
    {
        lock (_interactiveSourceGate) { _interactiveSourceEpoch++; _interactiveSources.Clear(); }
    }
}
