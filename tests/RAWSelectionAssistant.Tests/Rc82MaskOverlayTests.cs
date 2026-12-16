using System.Security.Cryptography;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class Rc82MaskOverlayTests
{
    [TestMethod]
    public void OverlayMatchesFrozenV1AcrossMappingStrokeOrderAndUnalignedEdges()
    {
        var random = new Random(97731);
        var strokes = Enumerable.Range(0, 40).Select(i => new StudioMaskStroke(
            Enumerable.Range(0, 1 + i).Select(j => new StudioMaskPoint(
                Math.Clamp(.04 + .02 * j + .09 * Math.Cos(i), 0, 1), random.NextDouble())).ToArray(),
            i % 5 == 0 ? .001 : .03, (i % 3) * .5, .61, .8, Erase: i % 3 == 2)).ToArray();
        var geometry = new ProfessionalRawGeometry(.1, .15, .8, .7, 1, true, 2) { StraightenDegrees = 7 };
        foreach (bool inverted in new[] { false, true })
        {
            var mask = new StudioLocalMask(strokes, inverted).Freeze();
            Check(mask, 1.5, 65, 33, null);
            Check(mask, .75, 43, 61, (x, y) =>
            {
                var (a, b) = geometry.SourceTuple(x, y, .75);
                return (a, b, x > .2 && y < .9);
            });
            Check(mask, 1.5, 49, 37, (x, y) => (Math.Sin(x * 47), Math.Cos(y * 31), true));
            Check(mask, 1e-8, 3, 17, (x, y) => (y, x, true));
            Check(mask, 1e8, 17, 3, null);
            Check(new StudioLocalMask([], inverted), 1, 23, 71, (x, y) => (x, y, x < .33));
            Check(new StudioLocalMask([new([new(.5, .5)], .25, 0, 1, 1)], inverted), 1, 34, 1, null);
        }
    }

    [TestMethod]
    public void CurvedMaskMatchesSecondReleaseBytesAndMappingIsEvaluatedOncePerCenter()
    {
        var strokes = Enumerable.Range(0, 20).Select(n => new StudioMaskStroke(
            Enumerable.Range(0, 1000).Select(i => new StudioMaskPoint(
                .05 + .9 * i / 999, .5 + .35 * Math.Sin(i * .01 + n))).ToArray(), .025, .5, .5, 1));
        var mask = new StudioLocalMask(strokes.ToArray()).Freeze();
        int calls = 0;
        byte[] pixels = StudioMaskRaster.Alpha(mask, 1.5, 512, 342, map: (u, v) =>
        {
            Interlocked.Increment(ref calls);
            return (u, v, true);
        });
        Assert.AreEqual(512 * 342, calls);
        // Packaged 53116ee7, prior untiled rasterizer on this exact 20-stroke fixture.
        Assert.AreEqual("27DBBF6D08C7FD066E13AFCA5D26EF62E02C03C4896696D5572797B5CE490200",
            Convert.ToHexString(SHA256.HashData(pixels)));
    }

    [TestMethod]
    public void InvalidMappedAreasStayTransparentAndCancellationStopsPublication()
    {
        var mask = new StudioLocalMask([new([new(.1, .9)], .03, .4, .5, 1)], true).Freeze();
        var bytes = StudioMaskRaster.Alpha(mask, 1, 768, 39, map: (_, _) => (double.NaN, double.NaN, false));
        Assert.IsTrue(bytes.All(x => x == 0));
        using var source = new CancellationTokenSource();
        int calls = 0;
        Assert.ThrowsExactly<OperationCanceledException>(() => StudioMaskRaster.Alpha(mask, 1, 768, 768, source.Token,
            (x, y) => { if (Interlocked.Increment(ref calls) == 70) source.Cancel(); return (x, y, true); }));
        Assert.IsLessThan(768 * 768, calls);
        Assert.ThrowsExactly<OperationCanceledException>(() => StudioMaskRaster.Alpha(mask, 1, 1, 1, source.Token));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StudioMaskRaster.Alpha(mask, 0, 1, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StudioMaskRaster.Alpha(mask, 1, 769, 1));
    }

    private static void Check(StudioLocalMask mask, double aspect, int width, int height,
        Func<double, double, (double X, double Y, bool Valid)>? map)
    {
        var sampler = mask.Compile(aspect);
        var expected = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            double u = (x + .5) / width, v = (y + .5) / height;
            var p = map?.Invoke(u, v) ?? (u, v, true);
            if (!p.Item3) continue;
            int i = (y * width + x) * 4;
            expected[i + 2] = expected[i + 3] = (byte)Math.Clamp(Math.Round(sampler(p.Item1, p.Item2) * 128), 0, 128);
        }
        CollectionAssert.AreEqual(expected, StudioMaskRaster.Alpha(mask, aspect, width, height, map: map));
    }
}
