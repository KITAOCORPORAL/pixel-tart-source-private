using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.AssetLibrary.VisualAnalysis;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.Services;

/// <summary>Display-only RGB24 adapter. Never feed this bitmap into a professional TIFF export.</summary>
public static class RawDisplayBitmapAdapter
{
    internal static bool UseRegionalDisplay(HighBitDepthImageBuffer source) => (long)source.Width * source.Height > 4L * 1024 * 1024;

    internal static BitmapSource ToBitmap(HighBitDepthImageBuffer source, CancellationToken token)
    {
        if (!UseRegionalDisplay(source)) return ToBitmap(source.ToVisualRgb24(token));
        var stride = checked(source.Width * 3);
        return FromRows(source.Width, source.Height,
            (y, row) => source.CopyVisualRgb24(checked(y * stride), row.Span, token), token);
    }

    internal static BitmapSource FromRows(int width, int height, Action<int, Memory<byte>> fill, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var bytes = checked((long)width * height * 3);
        using var budget = StudioGlobalResources.ReserveWork(checked((long)width * height * 7 + ((long)width * 3 + 3)));
        // Feed the in-box decoder a top-down 24-bit BMP one row at a time. Cache OnLoad
        // detaches the resulting immutable RGB24 bitmap. No writable/back presentation
        // surface, temporary file, unmanaged full-frame array or RAW data leaves this scope.
        using var stream = new PackedRgb24RowStream(width, height, fill, token);
        try
        {
            var decoded = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile,
                BitmapCacheOption.None).Frames[0];
            var rgb = new FormatConvertedBitmap(decoded, PixelFormats.Rgb24, null, 0);
            StudioPreviewDiagnostics.Checkpoint("legacy-rgb24-before-native-cache", bytes);
            var bitmap = new CachedBitmap(rgb, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            token.ThrowIfCancellationRequested();
            bitmap.Freeze();
            StudioPreviewDiagnostics.Checkpoint("legacy-rgb24-after-native-cache", bytes);
            return bitmap;
        }
        catch (Exception) when (token.IsCancellationRequested) { throw new OperationCanceledException(token); }
    }

    public static BitmapSource ToBitmap(VisualPixelBuffer pixels)
    {
        // WIC copies the pixels during Create; an exact backing array needs no managed duplicate.
        // A slice still needs a copy so its offset and length remain authoritative.
        var data = MemoryMarshal.TryGetArray(pixels.Rgb24, out ArraySegment<byte> segment)
            && segment.Offset == 0 && segment.Array is not null && segment.Count == segment.Array.Length
            ? segment.Array : pixels.Rgb24.ToArray();
        var bitmap = BitmapSource.Create(pixels.Width, pixels.Height, 96, 96, PixelFormats.Rgb24, null,
            data, checked(pixels.Width * 3));
        bitmap.Freeze();
        return bitmap;
    }
}
