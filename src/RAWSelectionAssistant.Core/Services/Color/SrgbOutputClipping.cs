using RAWSelectionAssistant.Core.Services.AssetLibrary.VisualAnalysis;

namespace RAWSelectionAssistant.Core.Services.Color;

/// <summary>Inspect the final encoded sRGB float result, before the output adapter clamps and quantizes it.</summary>
public static class SrgbOutputClipping
{
    public static VisualPixelBuffer Inspect(HighBitDepthImageBuffer image, CancellationToken token = default)
    {
        if (!string.Equals(image.WorkingColorSpace, "sRGB", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("裁切检查需要已转换到 sRGB 的浮点图像。", nameof(image));

        var rgb = image.Rgb32.Span;
        var display = new byte[rgb.Length];
        for (int y = 0; y < image.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            for (int x = 0; x < image.Width; x++)
            {
                int i = (y * image.Width + x) * 3;
                float r = rgb[i], g = rgb[i + 1], b = rgb[i + 2];
                int high = Channels(r >= 1, g >= 1, b >= 1);
                int low = Channels(r <= 0, g <= 0, b <= 0);
                int marked = low != 0 && ((x + y) & 7) < 3 ? low : high;
                if (marked != 0)
                {
                    display[i] = (byte)((marked & 4) != 0 ? 255 : 0);
                    display[i + 1] = (byte)((marked & 2) != 0 ? 255 : 0);
                    display[i + 2] = (byte)((marked & 1) != 0 ? 255 : 0);
                }
                else
                {
                    // A dim neutral context keeps the characteristic shape of an unmarked highlight visible.
                    byte gray = (byte)Math.Round(64 * Math.Clamp(.2126 * r + .7152 * g + .0722 * b, 0, 1));
                    display[i] = display[i + 1] = display[i + 2] = gray;
                }
            }
        }
        return new(image.Width, image.Height, display);
    }

    private static int Channels(bool red, bool green, bool blue) => (red ? 4 : 0) | (green ? 2 : 0) | (blue ? 1 : 0);
}
