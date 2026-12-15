using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.RawToJpeg;

namespace PixelTart.Modules.AssetLibrary;

/// <summary>Camera-rendered JPEG for monitoring and thumbnails. RAW development and original-size inspection use a separate path.</summary>
public static class RawCameraPreview
{
    public static BitmapSource? Load(string path, int longestEdge, CancellationToken token)
    {
        if (longestEdge <= 0) throw new ArgumentOutOfRangeException(nameof(longestEdge));
        var embedded = RawFileInspection.TryReadCameraJpeg(path, token);
        if (embedded is null) return null;
        try { return Decode(embedded, longestEdge, token); }
        catch (Exception ex) when (ex is FileFormatException or IOException or NotSupportedException or ArgumentException) { return null; }
    }

    private static BitmapSource? Decode(EmbeddedRawJpeg embedded, int longestEdge, CancellationToken token)
    {
        using var stream = new MemoryStream(embedded.Bytes, writable: false);
        var options = BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.DelayCreation;
        var frame = new JpegBitmapDecoder(stream, options, BitmapCacheOption.None).Frames[0];
        int width = frame.PixelWidth, height = frame.PixelHeight;
        if (width < 1 || height < 1 || (long)width * height > 128_000_000) return null;
        var orientation = embedded.Orientation;
        try
        {
            if (frame.Metadata is BitmapMetadata metadata &&
                metadata.GetQuery("/app1/ifd/{ushort=274}") is ushort value && value is >= 1 and <= 8)
                orientation = value;
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException)
        {
            // Some JPEGs omit a readable EXIF block. Use the RAW container's orientation.
        }
        stream.Position = 0;
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (Math.Max(width, height) > longestEdge)
        {
            if (width >= height) bitmap.DecodePixelWidth = longestEdge;
            else bitmap.DecodePixelHeight = longestEdge;
        }
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        token.ThrowIfCancellationRequested();
        if (orientation < 2) return bitmap;
        var matrix = orientation switch
        {
            2 => new Matrix(-1, 0, 0, 1, 0, 0), 3 => new Matrix(-1, 0, 0, -1, 0, 0),
            4 => new Matrix(1, 0, 0, -1, 0, 0), 5 => new Matrix(0, 1, 1, 0, 0, 0),
            6 => new Matrix(0, 1, -1, 0, 0, 0), 7 => new Matrix(0, -1, -1, 0, 0, 0),
            _ => new Matrix(0, -1, 1, 0, 0, 0)
        };
        var upright = new TransformedBitmap(bitmap, new MatrixTransform(matrix));
        upright.Freeze();
        return upright;
    }
}
