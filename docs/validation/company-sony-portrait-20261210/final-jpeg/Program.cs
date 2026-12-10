extern alias oldProduct;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Services;
using Baseline = oldProduct::RAWSelectionAssistant.Services;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args[0] == "--fixtures")
        {
            for (ushort orientation = 1; orientation <= 8; orientation++)
                WriteFixture(args[1], orientation, false, true);
            WriteFixture(args[1], 6, true, true);
            WriteFixture(args[1], 8, false, false);
            return;
        }
        if (File.Exists(args[2])) throw new IOException("Output already exists");
        switch (args[1])
        {
            case "baseline":
                Baseline.StudioQuickExport.Encode(Baseline.StudioQuickExport.Load(args[0]), "FRAME.ARW", args[2], Baseline.StudioExportFormat.Jpeg);
                break;
            case "fixed":
                StudioQuickExport.EncodeRawIntermediate(args[0], "FRAME.ARW", args[2], StudioExportFormat.Jpeg, CancellationToken.None);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(args));
        }
    }

    private static void WriteFixture(string directory, ushort orientation, bool alpha, bool tagged)
    {
        const int width = 63, height = 41;
        int channels = alpha ? 4 : 3;
        var pixels = new ushort[width * height * channels];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = (ushort)((i * 197 + 31) % 65536);
        var bitmap = BitmapSource.Create(width, height, 240, 240, alpha ? PixelFormats.Rgba64 : PixelFormats.Rgb48,
            null, pixels, width * channels * 2);
        var metadata = new BitmapMetadata("tiff");
        metadata.SetQuery("/ifd/{ushort=274}", orientation);
        var encoder = new TiffBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap, null, metadata, tagged ? new([new ColorContext(PixelFormats.Bgra32)]) : null));
        string name = $"small-{orientation}-{(alpha ? "rgba" : "rgb")}-{(tagged ? "icc" : "untagged")}.tif";
        using var output = new FileStream(Path.Combine(directory, name), FileMode.CreateNew);
        encoder.Save(output);
    }
}
