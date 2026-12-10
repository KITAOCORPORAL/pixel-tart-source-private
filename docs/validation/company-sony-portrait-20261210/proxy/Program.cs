using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Services.OnlineSelection;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var renderer = new WpfSelectionProxyRenderer(new UnexpectedRawDecoder());
        if (args[0] == "--bad-tiff")
        {
            var failure = false;
            try { renderer.RenderJpegAsync(args[1], Stream.Null, SelectionProxyOptions.OnlineDefault).GetAwaiter().GetResult(); }
            catch (Exception exception) when (exception is FileFormatException or NotSupportedException) { failure = true; }
            if (!failure) throw new InvalidDataException("Invalid TIFF unexpectedly produced a proxy.");
            using var exclusive = File.Open(args[1], FileMode.Open, FileAccess.Read, FileShare.None);
            return;
        }
        using var output = new FileStream(args[1], FileMode.CreateNew, FileAccess.Write, FileShare.None);
        renderer.RenderJpegAsync(args[0], output, SelectionProxyOptions.OnlineDefault).GetAwaiter().GetResult();
        using var released = File.Open(args[0], FileMode.Open, FileAccess.Read, FileShare.None);
    }

    private sealed class UnexpectedRawDecoder : IRawDecoder
    {
        public RawDecoderCapability GetCapability() => throw new InvalidOperationException();
        public Task<RawDecodedImage> DecodeAsync(string path, RawToJpegOptions options, CancellationToken token)
            => throw new InvalidOperationException("Prepared TIFFs must use the ordinary image path.");
    }
}
