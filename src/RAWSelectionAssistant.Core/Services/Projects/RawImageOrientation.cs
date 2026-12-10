using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Models;

namespace RAWSelectionAssistant.Core.Services.Projects;

/// <summary>Color Studio owns upright pixels so viewport, sampling, analysis and export share one coordinate system.</summary>
public static class RawImageOrientation
{
    public static HighBitDepthImageBuffer NormalizePixels(HighBitDepthImageBuffer source, CancellationToken token = default)
    {
        var orientation = source.Orientation;
        if (orientation is < 2 or > 8) return source;
        var swap = orientation >= 5; var width = swap ? source.Height : source.Width; var height = swap ? source.Width : source.Height;
        var pixels = new float[checked(width * height * 3)];
        for (var y = 0; y < source.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            for (var x = 0; x < source.Width; x++)
            {
                var (dx, dy) = MapToUpright(x, y, source.Width, source.Height, orientation);
                source.Rgb32.Span.Slice((y*source.Width+x)*3,3).CopyTo(pixels.AsSpan((dy*width+dx)*3,3));
            }
        }
        return new(width,height,pixels,source.SourceBitDepth,source.WorkingColorSpace,1,source.Metadata is null ? null : source.Metadata with {Orientation=1});
    }

    // Called with validated packed RGB48 from the Darkroom RAW decoder route.
    internal static HighBitDepthImageBuffer ConvertRgb48Upright(RawDecodedImage source, CancellationToken token) =>
        ConvertRgb48Upright(source.Width, source.Height, source.Rgb48Pixels!, source.Metadata,
            source.BitsPerChannel, token);

    internal static HighBitDepthImageBuffer ConvertRgb48Upright(int sourceWidth, int sourceHeight,
        ReadOnlySpan<ushort> rgb48, RawImageMetadata metadata, int bitsPerChannel, CancellationToken token)
    {
        var orientation = metadata.Orientation;
        if (sourceWidth <= 0 || sourceHeight <= 0 || rgb48.Length != checked(sourceWidth * sourceHeight * 3))
            throw new InvalidDataException("RAW RGB48 sample count does not match image dimensions.");

        var pixels = new float[rgb48.Length];
        if (orientation is < 2 or > 8)
        {
            const int chunk = 8192;
            var start = 0;
            while (start < rgb48.Length)
            {
                token.ThrowIfCancellationRequested();
                var end = start + Math.Min(chunk, rgb48.Length - start);
                for (var i = start; i < end; i++)
                    pixels[i] = rgb48[i] / 65535f;
                start = end;
            }
            return new(sourceWidth, sourceHeight, pixels, bitsPerChannel.ToString(), metadata.ColorSpace, orientation, metadata);
        }

        var swap = orientation >= 5;
        var width = swap ? sourceHeight : sourceWidth;
        var height = swap ? sourceWidth : sourceHeight;
        for (var y = 0; y < sourceHeight; y++)
        {
            token.ThrowIfCancellationRequested();
            for (var x = 0; x < sourceWidth; x++)
            {
                var (dx, dy) = MapToUpright(x, y, sourceWidth, sourceHeight, orientation);
                var input = (y * sourceWidth + x) * 3;
                var output = (dy * width + dx) * 3;
                pixels[output] = rgb48[input] / 65535f;
                pixels[output + 1] = rgb48[input + 1] / 65535f;
                pixels[output + 2] = rgb48[input + 2] / 65535f;
            }
        }

        return new(width, height, pixels, bitsPerChannel.ToString(), metadata.ColorSpace, 1,
            metadata with { Orientation = 1 });
    }

    private static (int X, int Y) MapToUpright(int x, int y, int width, int height, int orientation) => orientation switch
    {
        2 => (width - 1 - x, y),
        3 => (width - 1 - x, height - 1 - y),
        4 => (x, height - 1 - y),
        5 => (y, x),
        6 => (height - 1 - y, x),
        7 => (height - 1 - y, width - 1 - x),
        8 => (y, width - 1 - x),
        _ => (x, y)
    };
}
