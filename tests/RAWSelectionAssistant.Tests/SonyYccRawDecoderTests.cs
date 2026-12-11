using System.Runtime.InteropServices;
using System.Security.Cryptography;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.RawToJpeg;

namespace RAWSelectionAssistant.Tests;

[TestClass]
[DoNotParallelize]
public sealed class SonyYccRawDecoderTests
{
    private static string Fixture(string variable)
    {
        var path = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(path)) Assert.Inconclusive($"Supply the authorized external fixture via {variable}.");
        return path!;
    }

    private static string SourceDigest(string path)
    {
        using var source = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(source));
    }

    private static string PixelDigest(RawDecodedImage image) =>
        Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(image.Rgb48Pixels!.AsSpan())));

    [TestMethod]
    public async Task YccRaw2MatchesIndependentFullRgb48InBothOrientationsAndNativeViewingSamples()
    {
        var path = Fixture("KITAO_A7M4_YCC_RAW");
        Assert.AreEqual("6F596BB234EE5DE206C66594BC84205349C363FD6A89AE188FF76DAB7C5E53B9", SourceDigest(path));
        var decoder = new LibRawDecoder();
        var options = new RawToJpegOptions(AutoRotate: false, DecodeMode: RawDecodeMode.ProfessionalDecode);
        var original = await decoder.DecodeAsync(path, options);
        Assert.AreEqual((4624, 3080, 16, (ushort)8, "sRGB"),
            (original.Width, original.Height, original.BitsPerChannel, original.Metadata.Orientation, original.Metadata.ColorSpace));
        Assert.AreEqual("FD0BA3B8304C09374C0229ABFDE41C3A047E2205EC61CFA994D23546AA2B254F", PixelDigest(original));
        var upright = await decoder.DecodeAsync(path, options with { AutoRotate = true });
        Assert.AreEqual((3080, 4624, (ushort)1), (upright.Width, upright.Height, upright.Metadata.Orientation));
        Assert.AreEqual("4829350E31CBA75BC6000214A19CD0C0E8295747E2EE8C73024D5E9F844259B6", PixelDigest(upright));
        var proxy = await decoder.DecodeViewingProxyAsync(path, 1600);
        Assert.AreEqual((1600, 1066, 16, (ushort)8), (proxy.Width, proxy.Height, proxy.BitsPerChannel, proxy.Metadata.Orientation));
        Assert.AreEqual("5CBBF52A34D6436B1BA2F507F92CCBF9DCD8C3FD80EA469D57728909680B7D7A", PixelDigest(proxy));
    }

    [TestMethod]
    [DataRow("A", 1, "73C79FD9FBD73DFF89548B611AAEDC3C5A7E3412EC190C23881EA8434FF2214C", "4DEB99C773F3266BAA7CBE997556A28718B8F3ECF2281D5AB93AC16774EAFF29")]
    [DataRow("B", 8, "142D6B48607724AEA500AC64929E9DF1AC7DE0178065F0E09D6030155FF60EB8", "824C2A2145176C1B392E590690FBC59D6C93050B9656F1C466032250744F3D70")]
    public async Task ExistingA7M4BayerKeepsExactPublished934d0205Pixels(string role, int orientation, string fileSha, string pixelSha)
    {
        var path = Path.Combine(Fixture("KITAO_SONY_UPRIGHT_RAW_FIXTURES"), role, "FRAME.ARW");
        Assert.AreEqual(fileSha, SourceDigest(path));
        var output = await new LibRawDecoder().DecodeAsync(path, new RawToJpegOptions(AutoRotate: false, DecodeMode: RawDecodeMode.ProfessionalDecode));
        Assert.AreEqual((7028, 4688, 16, (ushort)orientation), (output.Width, output.Height, output.BitsPerChannel, output.Metadata.Orientation));
        Assert.AreEqual(pixelSha, PixelDigest(output));
    }
}
