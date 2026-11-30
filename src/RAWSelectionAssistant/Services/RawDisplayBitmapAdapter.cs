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
        var stride = checked(width * 3);
        const int blockHeight = 16;
        var bytes = new byte[checked(stride * Math.Min(blockHeight, height))];
        using var budget = StudioGlobalResources.ReserveWork(checked((long)width * height * 7 + bytes.Length));
        var bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Rgb24, null);
        for (var y = 0; y < height; y += blockHeight)
        {
            token.ThrowIfCancellationRequested();
            var rows = Math.Min(blockHeight, height - y);
            for (var i = 0; i < rows; i++) fill(y + i, bytes.AsMemory(i * stride, stride));
            bitmap.WritePixels(new System.Windows.Int32Rect(0, 0, width, rows), bytes, stride, 0, y);
        }
        token.ThrowIfCancellationRequested();
        bitmap.Freeze();
        return bitmap;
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
