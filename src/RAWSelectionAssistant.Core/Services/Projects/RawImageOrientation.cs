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
    internal static HighBitDepthImageBuffer ConvertRgb48Upright(RawDecodedImage source, CancellationToken token)
    {
        var orientation = source.Metadata.Orientation;
        if (orientation is < 2 or > 8) return HighBitDepthImageBuffer.FromRaw(source);

        var swap = orientation >= 5;
        var width = swap ? source.Height : source.Width;
        var height = swap ? source.Width : source.Height;
        var rgb48 = source.Rgb48Pixels!;
        var pixels = new float[checked(width * height * 3)];
        for (var y = 0; y < source.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            for (var x = 0; x < source.Width; x++)
            {
                var (dx, dy) = MapToUpright(x, y, source.Width, source.Height, orientation);
                var input = (y * source.Width + x) * 3;
                var output = (dy * width + dx) * 3;
                pixels[output] = rgb48[input] / 65535f;
                pixels[output + 1] = rgb48[input + 1] / 65535f;
                pixels[output + 2] = rgb48[input + 2] / 65535f;
            }
        }

        return new(width, height, pixels, source.BitsPerChannel.ToString(), source.Metadata.ColorSpace, 1,
            source.Metadata with { Orientation = 1 });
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
