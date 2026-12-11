using RAWSelectionAssistant.Core.Services.Color;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class SrgbOutputClippingTests
{
    [TestMethod]
    public void ReadsAllSevenChannelCombinationsBeforeRoundingOrClamping()
    {
        float[] patches = [.9999f, .001f, .5f, 1, .3f, .2f, .3f, 1.02f, .2f, .2f, .3f, 1,
            1.1f, 1, .3f, 1, .3f, 1, .2f, 1, 1.3f, 1.2f, 1, 1];
        using var image = new HighBitDepthImageBuffer(8, 1, patches);
        byte[] before = image.ToVisualRgb24().Rgb24.ToArray();
        byte[] warning = SrgbOutputClipping.Inspect(image).Rgb24.ToArray();
        Assert.AreEqual((byte)255, before[0]);
        Assert.AreEqual((byte)0, before[1]);
        Assert.IsTrue(warning[0] == warning[1] && warning[1] == warning[2] && warning[0] <= 64);
        CollectionAssert.AreEqual(new byte[] { 255,0,0, 0,255,0, 0,0,255, 255,255,0, 255,0,255, 0,255,255, 255,255,255 }, warning[3..]);
        CollectionAssert.AreEqual(before, image.ToVisualRgb24().Rgb24.ToArray());
        CollectionAssert.AreEqual(patches, image.Rgb32.ToArray());
    }

    [TestMethod]
    public void ShowsShadowChannelsAndBothEndsInTheSamePixel()
    {
        using var mixed = new HighBitDepthImageBuffer(8, 1, Enumerable.Repeat(new[] { -.01f, 1.01f, .3f }, 8).SelectMany(p => p).ToArray());
        byte[] marked = SrgbOutputClipping.Inspect(mixed).Rgb24.ToArray();
        CollectionAssert.AreEqual(new byte[] { 255,0,0 }, marked[..3]);
        CollectionAssert.AreEqual(new byte[] { 0,255,0 }, marked[12..15]);
        using var unswitched = new HighBitDepthImageBuffer(1, 1, new[] { 1.1f, .2f, .4f }, workingColorSpace: "ACEScg");
        Assert.ThrowsExactly<ArgumentException>(() => SrgbOutputClipping.Inspect(unswitched));
    }
}
