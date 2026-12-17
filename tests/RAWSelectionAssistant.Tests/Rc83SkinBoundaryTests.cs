using System.Text.Json;
using RAWSelectionAssistant.Core.Services.AssetLibrary.VisualAnalysis;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class Rc83SkinBoundaryTests
{
    private static ColorAdjustmentStackNode Skin(int amount, int version = SkinToneV2.BoundaryProtectedVersion) =>
        new(Guid.NewGuid(), ColorStudioNodeType.SkinTone, "Skin", NumericParameters: new Dictionary<string, double>
        {
            ["skin_version"] = version, ["target_chroma"] = .06, ["target_lightness"] = .65,
            ["lightness_uniformity"] = amount
        });

    private static HighBitDepthImageBuffer EdgeFixture()
    {
        const int width = 512, height = 240;
        var rgb = new float[width * height * 3];
        double[] bands = [.18, .4, .65, .85, .96];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            double texture = .009 * Math.Sin(2 * Math.PI * x / 7) * Math.Cos(2 * Math.PI * y / 9)
                + .004 * ((x + y) % 2 == 0 ? 1 : -1);
            double chroma = x >= 448 ? 0 : .06;
            var value = OklabColorSpace.ToSrgbGamutMappedFloat(new(bands[y / 48] + texture,
                Math.Cos(Math.PI / 4) * chroma, Math.Sin(Math.PI / 4) * chroma));
            int i = (y * width + x) * 3;
            rgb[i] = (float)value.R; rgb[i + 1] = (float)value.G; rgb[i + 2] = (float)value.B;
        }
        return new(width, height, rgb);
    }

    [TestMethod]
    public void FullNeutralStripIsProtectedWithoutDisablingUniformityOrMigratingOldPixels()
    {
        using var source = EdgeFixture();
        using var legacy = ColorStudioToolProcessor.Apply(source, Skin(30, 2));
        double max = 0;
        for (int y = 0; y < source.Height; y++)
        for (int i = (y * source.Width + 448) * 3; i < (y + 1) * source.Width * 3; i++)
            max = Math.Max(max, Math.Abs(legacy.Rgb32.Span[i] - source.Rgb32.Span[i]));
        Assert.AreEqual(.03760319948, max, 2e-6, "Explicit early V2 retains its original rendering");
        foreach (var amount in new[] { 0, 30, 50, 70 })
        {
            using var result = ColorStudioToolProcessor.Apply(source, Skin(amount));
            if (amount == 0) Assert.IsTrue(result.Rgb32.Span.SequenceEqual(source.Rgb32.Span));
            for (int y = 0; y < source.Height; y++)
            {
                int start = (y * source.Width + 448) * 3;
                Assert.IsTrue(source.Rgb32.Span.Slice(start, 64 * 3).SequenceEqual(result.Rgb32.Span.Slice(start, 64 * 3)));
            }
            var l = Light(result, 100, 72);
            Assert.AreEqual(.4 + .25 * amount / 100, l, .022, "Uniformity must still move the selected area");
            foreach (int y in new[] { 24, 72, 120, 168, 216 })
            {
                double contrast = 0, original = 0;
                for (int x = 32; x < 404; x++)
                {
                    original += Math.Pow(Light(source, x, y) - Light(source, x - 1, y), 2);
                    contrast += Math.Pow(Light(result, x, y) - Light(result, x - 1, y), 2);
                }
                Assert.AreEqual(1d, Math.Sqrt(contrast / original), .08);
            }
        }
    }

    private static double Light(HighBitDepthImageBuffer image, int x, int y)
    {
        var px = image.Rgb32.Span.Slice((image.Width * y + x) * 3, 3);
        return OklabColorSpace.FromSrgb(px[0], px[1], px[2]).L;
    }

    [TestMethod]
    public void LocalMaskSeparatesSameColoredClothingAndSurvivesGraphReopen()
    {
        using var source = EdgeFixture();
        var layer = Skin(70) with { CompositeVersion = 2, LocalMask = new([new([new(.25, .30)], .12, .4, 1, 1)]) };
        var stack = new ColorAdjustmentStack([layer], ProcessingVersion: 2);
        stack = stack with { Graph = StudioNodeGraph.FromSerial(stack.Nodes) with { Version = 2 } };
        var analysis = ColorStudioProcessingAnalysis.Create(new VisualPixelBuffer(1,1,new byte[3]),stack,null);
        var pipeline = new ColorStudioRenderPipeline();
        using var outside = ColorStudioToolProcessor.Apply(source, layer);
        using var output = pipeline.Render(source,analysis,null,stack,captureNodeDiagnostics:false).ProcessingPixels!;
        var reopened = JsonSerializer.Deserialize<ColorAdjustmentStack>(JsonSerializer.Serialize(stack))!;
        using var again = pipeline.Render(source,analysis,null,reopened,captureNodeDiagnostics:false).ProcessingPixels!;
        Assert.IsTrue(output.Rgb32.Span.SequenceEqual(again.Rgb32.Span));
        Assert.IsGreaterThan(.1, Light(outside,320,72) - Light(source,320,72));
        Assert.AreEqual(Light(source,320,72), Light(output,320,72), 1e-7);
        Assert.AreEqual(Light(outside,128,72), Light(output,128,72), 1e-7);
        Assert.Throws<NotSupportedException>(() => new ProfessionalRawLocalEdits(reopened).Freeze());
        Assert.Throws<NotSupportedException>(() => ColorStudioRenderPipeline.ApplyPointEffect(source, layer));
        Assert.ThrowsExactly<ArgumentException>(() => ColorStudioToolProcessor.Apply(source, Skin(0, 202)));
    }
}
