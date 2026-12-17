using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.Tests;

[TestClass, DoNotParallelize]
public sealed class Rc83ComputeTests
{
    private static ColorAdjustmentStackNode Tone(params (string Name, double Value)[] p) =>
        new(Guid.NewGuid(), ColorStudioNodeType.BasicTone, "Tone", NumericParameters: p.ToDictionary(v => v.Name, v => v.Value))
        { WideToolVersion = 2, CompositeVersion = 2 };
    private static LinearGraphV8 Graph(string space, params ColorAdjustmentStackNode[] nodes) =>
        new(new(nodes, WorkingSpace: space, ProcessingVersion: 8), 1);

    private sealed class PreviewBackend : ILinearGraphComputeBackend, ILinearGraphPreviewPolicy
    {
        public int Calls, Admissions;
        public bool Accept(LinearGraphComputePlan plan, int pixels) { Admissions++; return pixels >= 196608; }
        public float[] Execute(LinearGraphComputePlan plan, ReadOnlyMemory<float> input, CancellationToken token, out LinearGraphComputeTiming timing)
        {
            Calls++;
            timing = new("fault", 0, 0, 0, 0, 0, 0);
            throw new OutOfMemoryException("Test allocation failure");
        }
    }

    [TestMethod]
    public void CompiledToneUsesOnlyItsOwnSlotsAndRetainsV1BackendBoundary()
    {
        foreach (var space in new[] { LinearGraphV8.Romm, LinearGraphV8.Ap1, LinearGraphV8.SRgb })
        {
            var tone = Tone(("shadows", 22), ("highlights", -67), ("blacks", -12), ("whites", 29), ("saturation", 54));
            var graph = Graph(space, Tone(("contrast", 38)), tone, Tone(("exposure", 1)));
            var plan = graph.PreviewComputePlan;
            Assert.IsNotNull(plan);
            Assert.IsTrue(plan.ExtendedTone);
            Assert.IsNull(graph.ComputePlan);
            var p = plan.Parameters.Span;
            Assert.AreEqual(0f, p[40]);
            Assert.AreEqual(-1f, p[60]);
            Assert.AreEqual(0f, p[80]);
            CollectionAssert.AreEqual(new[] { -67 * .008f, 22 * .008f, 29 * .004f, -12 * .004f, 54 * .01f }, p.Slice(51, 5).ToArray());
            Assert.AreEqual(2f, p[66]);
            Assert.IsNull(Graph(space, tone, Tone(("keyVersion", 1), ("keySOn", 1))).PreviewComputePlan);
            Assert.IsNull(Graph(space, tone with { LocalMask = new([]) }).PreviewComputePlan);
            Assert.IsFalse(Graph(space, Tone(("exposure", 1))).PreviewComputePlan!.ExtendedTone);
        }
    }

    [TestMethod]
    public void DeclinedOrFailedPreviewNeverReturnsPartialDataAndCancellationPropagates()
    {
        var graph = Graph(LinearGraphV8.Ap1, Tone(("saturation", 16)));
        var backend = new PreviewBackend();
        using var owner = LinearGraphCompute.Register(backend);
        var pixels = new float[196608 * 3]; pixels[2] = -1; pixels[^1] = 4;
        Assert.IsFalse(LinearGraphCompute.TryExecute(graph, pixels.AsMemory(0, 320 * 213 * 3), default, out _));
        Assert.AreEqual(0, backend.Calls);
        Assert.IsFalse(LinearGraphCompute.TryExecute(graph, pixels, default, out var output));
        Assert.IsNull(output);
        Assert.AreEqual(2, backend.Admissions);
        Assert.AreEqual(1, backend.Calls);
        Assert.AreEqual(-1f, pixels[2]); Assert.AreEqual(4f, pixels[^1]);
        Assert.Throws<OperationCanceledException>(() => LinearGraphCompute.TryExecute(graph, pixels, new(true), out _));
        Assert.AreEqual(1, backend.Calls);
    }
}
