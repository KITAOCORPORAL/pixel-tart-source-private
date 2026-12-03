using RAWSelectionAssistant.Core.Services.AssetLibrary.VisualAnalysis;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.Tests;

[TestClass, DoNotParallelize]
public sealed class RasterPromotionOwnershipTests
{
    private static ColorAdjustmentStackNode Exposure() => new(Guid.NewGuid(), ColorStudioNodeType.BasicTone, "Exposure",
        NumericParameters: new Dictionary<string, double> { ["exposure"] = 1.25 });

    private static VisualPixelBuffer Chart(int width, int height) => new(width, height,
        Enumerable.Range(0, width * height * 3).Select(i => (byte)(i * 37 % 256)).ToArray(),
        Enumerable.Range(0, width * height).Select(i => (byte)(i * 13 % 256)).ToArray());

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void PromotedAndBorrowedInputsHaveIdenticalWorkingDisplayAndDiagnosticPixels(bool masked, bool diagnostics)
    {
        var raster = Chart(31, 23);
        var node = Exposure();
        if (masked) node = node with { CompositeVersion = 1, LocalMask = new([new([new(.15, .55), new(.7, .33)], .2, .4, .6, .9)]) };
        var stack = new ColorAdjustmentStack([node], ProcessingVersion: 2);
        var analysis = ColorStudioProcessingAnalysis.Create(raster, stack, null);
        var pipeline = new ColorStudioRenderPipeline();
        using var master = HighBitDepthImageBuffer.FromVisualRgb24(raster);
        var original = master.Rgb32.ToArray();
        var borrowed = pipeline.Render(master, analysis, null, stack, captureNodeDiagnostics: diagnostics, alpha: raster.Alpha);
        using var borrowedResult = borrowed.ProcessingPixels!;
        var promoted = pipeline.Render(raster, analysis, null, stack, captureNodeDiagnostics: diagnostics);
        using var promotedResult = promoted.ProcessingPixels!;
        CollectionAssert.AreEqual(original, master.Rgb32.ToArray(), "Borrowed masters must remain unmodified and live.");
        Assert.IsFalse(original.AsSpan().SequenceEqual(promotedResult.Rgb32.Span));
        CollectionAssert.AreEqual(borrowedResult.Rgb32.ToArray(), promotedResult.Rgb32.ToArray());
        CollectionAssert.AreEqual(borrowed.Pixels.Rgb24.ToArray(), promoted.Pixels.Rgb24.ToArray());
        CollectionAssert.AreEqual(borrowed.Pixels.Alpha.ToArray(), promoted.Pixels.Alpha.ToArray());
        Assert.AreEqual(borrowed.Pipeline, promoted.Pipeline);
        CollectionAssert.AreEqual(borrowed.Precision!.Stages.ToArray(), promoted.Precision!.Stages.ToArray());
        Assert.HasCount(diagnostics ? 1 : 0, promoted.NodeOutputs);
        if (diagnostics)
        {
            CollectionAssert.AreEqual(borrowed.NodeInputs![node.Id].Rgb24.ToArray(), promoted.NodeInputs![node.Id].Rgb24.ToArray());
            CollectionAssert.AreEqual(borrowed.NodeOutputs[0].Rgb24.ToArray(), promoted.NodeOutputs[0].Rgb24.ToArray());
        }
        else Assert.HasCount(0, promoted.NodeInputs!);
    }

    [TestMethod]
    public void PromotedSerialRasterDoesNotAllocateTwoFullFloatPlanesForDisabledRecipe()
    {
        // A disabled PV2 node returns its untouched working plane. Both routes perform
        // the same promotion and display quantization, but a borrowed master must be cloned.
        var raster = Chart(256, 192);
        var stack = new ColorAdjustmentStack([Exposure() with { Enabled = false }], ProcessingVersion: 2);
        var analysis = ColorStudioProcessingAnalysis.Create(raster, stack, null);
        var pipeline = new ColorStudioRenderPipeline();
        long Allocation(bool borrowed)
        {
            var start = GC.GetAllocatedBytesForCurrentThread();
            if (borrowed)
            {
                using var master = HighBitDepthImageBuffer.FromVisualRgb24(raster);
                using var result = pipeline.Render(master, analysis, null, stack, captureNodeDiagnostics: false).ProcessingPixels!;
                Assert.AreNotSame(master, result);
            }
            else { using var result = pipeline.Render(raster, analysis, null, stack, captureNodeDiagnostics: false).ProcessingPixels!; }
            return GC.GetAllocatedBytesForCurrentThread() - start;
        }
        Allocation(true); Allocation(false); // Warm the exact synchronous paths before comparing.
        var delta = Allocation(true) - Allocation(false);
        Assert.IsGreaterThan((long)raster.Rgb24.Length * sizeof(float) - 8192, delta,
            $"Expected to avoid one promoted RGB plane; measured {delta} fewer bytes.");
    }

    [TestMethod]
    public void CancellationDuringMaskCompositionReleasesWorkingBuffersAndPreservesBorrowedSource()
    {
        var raster = Chart(32, 24);
        var node = Exposure() with { CompositeVersion = 1, Opacity = .8 };
        var stack = new ColorAdjustmentStack([node], ProcessingVersion: 2);
        var analysis = ColorStudioProcessingAnalysis.Create(raster, stack, null);
        using var cts = new CancellationTokenSource();
        using var master = HighBitDepthImageBuffer.FromVisualRgb24(raster);
        var original = master.Rgb32.ToArray();
        var before = StudioGlobalResources.AccountedBytes;
        using (GraphPixelAllocation.Enter())
        {
            var masks = new Dictionary<Guid, Func<double, double, double>> { [node.Id] = (_, _) => { cts.Cancel(); return 1; } };
            Assert.ThrowsExactly<OperationCanceledException>(() => new ColorStudioRenderPipeline().Render(master, analysis,
                null, stack, cts.Token, captureNodeDiagnostics: false, compiledMasks: masks));
        }
        Assert.IsTrue(cts.IsCancellationRequested);
        CollectionAssert.AreEqual(original, master.Rgb32.ToArray());
        Assert.AreEqual(before, StudioGlobalResources.AccountedBytes, "Cancelled serial work must release every claimed backing lease.");
    }
}
