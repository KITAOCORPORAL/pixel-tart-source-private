using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass, DoNotParallelize]
public sealed class ExposureBrushShapeTests
{
    private sealed record Brush(double Radius, double Feather, double Flow, double Density);
    private sealed record PathInput(bool Erase, int[][] Points);
    private sealed record Probe(string Role, int[] Xy, double Weight);
    private sealed record Shape(string Name, PathInput[] Strokes, Probe[] Probes);
    private sealed record Fixture(int Width, int Height, string Source, string SourceSha256,
        double ExposureEv, Brush Brush, Shape[] Cases);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private const string RelativeFixture = "docs/validation/company-darkroom-brush-shapes-20261208/replay";

    [TestMethod]
    [DataRow("collar")]
    [DataRow("self-crossing")]
    [DataRow("overlap")]
    [DataRow("local-erase")]
    public Task StrokeHasExpectedMaskExposureHistoryAndReopenedFrame(string name) => RunSta(async () =>
    {
        EnsureTestApplication();
        var folder = Path.Combine(TestResources.Root, RelativeFixture);
        var fixture = JsonSerializer.Deserialize<Fixture>(File.ReadAllText(Path.Combine(folder, "SHAPES.json")), Json)!;
        var shape = fixture.Cases.Single(item => item.Name == name);
        var source = Path.Combine(folder, fixture.Source);
        Assert.AreEqual(fixture.SourceSha256, Hash(File.ReadAllBytes(source)));
        var scratch = Directory.CreateTempSubdirectory("kitao-shape-");
        try
        {
            var photo = Path.Combine(scratch.FullName, fixture.Source);
            File.Copy(source, photo);
            var session = Path.Combine(scratch.FullName, "shape.ptstudio.json");
            var dialogs = new CompanyViewingMeasurementsTests.Dialogs();
            var evidence = new List<object>();
            string frameHash, recipe, coverageHash;
            Guid? version;
            Guid targetId;
            bool diagnostic;
            using (var vm = new ReferenceColorWorkspaceViewModel(dialogs))
            {
                diagnostic = vm.Editor.LocalCompositeEditingAvailable;
                if (!diagnostic && !TetherReferenceModeViewModel.ExposureBrushCandidateAvailable)
                    Assert.Inconclusive("Run with ExposureBrushCandidateBuild or WholeAppDiagnosticBuild.");
                if (!diagnostic && shape.Strokes.Any(s => s.Erase))
                    Assert.Inconclusive("The ordinary exposure brush intentionally has no eraser. Run this case in WholeAppDiagnosticBuild.");
                await vm.LoadTargetAsync(photo);
                var exposure = ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.BasicTone).Single(p => p.Key == "exposure");
                vm.Editor.SetToolParameter(exposure, fixture.ExposureEv);
                vm.Editor.SelectedAdjustmentNode = vm.Editor.ToolNode(ColorStudioNodeType.BasicTone);
                var original = Pixels(vm.TargetImage!, fixture);
                var global = await Render(vm, fixture);
                version = vm.ActiveTarget!.ActiveEditVersionId;
                targetId = vm.ActiveTarget.Id;
                var expectedStrokes = new List<StudioMaskStroke>();
                foreach (var input in shape.Strokes)
                {
                    var before = MaskJson(vm);
                    var previousFrame = Hash(await Render(vm, fixture));
                    var points = input.Points.Select(xy => new StudioMaskPoint((xy[0] + .5) / fixture.Width, (xy[1] + .5) / fixture.Height)).ToArray();
                    var b = fixture.Brush;
                    var stroke = new StudioMaskStroke(points, b.Radius, b.Feather, b.Flow, b.Density, input.Erase);
                    expectedStrokes.Add(stroke);
                    if (diagnostic) vm.Editor.AddMaskStroke(stroke);
                    else
                    {
                        var identity = vm.GetExposureBrushTarget(out var reason);
                        Assert.IsNotNull(identity, reason);
                        Assert.IsTrue(vm.ApplyExposureBrushStroke(identity, points));
                    }
                    var after = MaskJson(vm);
                    Assert.AreEqual(JsonSerializer.Serialize(new StudioLocalMask(expectedStrokes)), after);
                    var painted = Hash(await Render(vm, fixture));
                    Assert.AreNotEqual(previousFrame, painted, "Each applied stroke must change visible pixels");
                    await vm.PhotoGradeUndoCommand.ExecuteAsync(null);
                    Assert.AreEqual(before, MaskJson(vm));
                    Assert.AreEqual(previousFrame, Hash(await Render(vm, fixture)), "Undo must restore the whole prior frame");
                    await vm.PhotoGradeRedoCommand.ExecuteAsync(null);
                    Assert.AreEqual(after, MaskJson(vm));
                    Assert.AreEqual(painted, Hash(await Render(vm, fixture)), "Redo must restore the whole painted frame");
                }
                var mask = Node(vm).LocalMask!;
                recipe = MaskJson(vm);
                var weight = mask.Compile((double)fixture.Width / fixture.Height);
                coverageHash = CoverageHash(weight, fixture);
                var final = await Render(vm, fixture);
                frameHash = Hash(final);
                foreach (var probe in shape.Probes)
                {
                    int x = probe.Xy[0], y = probe.Xy[1], offset = (y * fixture.Width + x) * 3;
                    double actual = weight((x + .5) / fixture.Width, (y + .5) / fixture.Height);
                    Assert.AreEqual(probe.Weight, actual, 1e-10, probe.Role);
                    for (int c = 0; c < 3; c++)
                    {
                        Assert.IsGreaterThan(original[offset + c] + 8, (int)global[offset + c], "Source and full-exposure controls must discriminate");
                        double expected = original[offset + c] + (global[offset + c] - original[offset + c]) * probe.Weight;
                        Assert.AreEqual(expected, final[offset + c], 1, $"{name} {probe.Role} RGB channel {c}");
                    }
                    evidence.Add(new {probe.Role, probe.Xy, expectedWeight = probe.Weight, actualWeight = actual,
                        zeroEvRgb = Triplet(original, offset), globalEvRgb = Triplet(global, offset), localEvRgb = Triplet(final, offset)});
                }
                await vm.SaveSessionAsync(session);
            }
            using (var reopened = new ReferenceColorWorkspaceViewModel(dialogs))
            {
                await reopened.LoadSessionAsync(session);
                Assert.AreEqual(targetId, reopened.ActiveTarget!.Id);
                Assert.AreEqual(version, reopened.ActiveTarget.ActiveEditVersionId);
                Assert.AreEqual(fixture.SourceSha256, reopened.ActiveTarget.SourceHash, true);
                Assert.AreEqual(recipe, MaskJson(reopened));
                Assert.AreEqual(coverageHash, CoverageHash(Node(reopened).LocalMask!.Compile((double)fixture.Width / fixture.Height), fixture));
                Assert.AreEqual(frameHash, Hash(await Render(reopened, fixture)));
            }
            var outDir = Environment.GetEnvironmentVariable("KITAO_BRUSH_SHAPE_RESULTS");
            if (!string.IsNullOrWhiteSpace(outDir))
            {
                Directory.CreateDirectory(outDir);
                var build = diagnostic ? "diagnostic" : "candidate";
                var result = new {name, build, sourceSha256=fixture.SourceSha256, buildVersion=typeof(ReferenceColorWorkspaceViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                    appDllSha256=Hash(File.ReadAllBytes(typeof(ReferenceColorWorkspaceViewModel).Assembly.Location)), coreDllSha256=Hash(File.ReadAllBytes(typeof(StudioLocalMask).Assembly.Location)),
                    undoRedoFramePairs=shape.Strokes.Length, reopenedPhotoAndVariantMatched=true, reopenedRecipeMatched=true, fullFrameRgb24Sha256=frameHash,
                    fullCoverageFloat32LeSha256=coverageHash, samples=evidence};
                await File.WriteAllTextAsync(Path.Combine(outDir, $"{build}-{name}.json"), JsonSerializer.Serialize(result, Json));
            }
        }
        finally { scratch.Delete(true); }
    });

    private static ColorAdjustmentStackNode Node(ReferenceColorWorkspaceViewModel vm) => vm.Editor.ToolNode(ColorStudioNodeType.BasicTone)!;
    private static string MaskJson(ReferenceColorWorkspaceViewModel vm) => JsonSerializer.Serialize(Node(vm).LocalMask);
    private static int[] Triplet(byte[] pixels, int offset) => [pixels[offset], pixels[offset + 1], pixels[offset + 2]];
    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static async Task<byte[]> Render(ReferenceColorWorkspaceViewModel vm, Fixture fixture)
    {
        await vm.Editor.ApplyCommand.ExecuteAsync(null);
        await vm.AnalysisWork;
        Assert.IsNotNull(vm.Editor.MatchedImage, vm.Editor.StatusText);
        return Pixels(vm.Editor.MatchedImage, fixture);
    }

    private static byte[] Pixels(BitmapSource image, Fixture fixture)
    {
        Assert.AreEqual(fixture.Width, image.PixelWidth);
        Assert.AreEqual(fixture.Height, image.PixelHeight);
        var rgb = new FormatConvertedBitmap(image, PixelFormats.Rgb24, null, 0);
        var result = new byte[fixture.Width * fixture.Height * 3];
        rgb.CopyPixels(result, fixture.Width * 3, 0);
        return result;
    }

    private static string CoverageHash(Func<double, double, double> sample, Fixture fixture)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        for (int y = 0; y < fixture.Height; y++)
            for (int x = 0; x < fixture.Width; x++)
                writer.Write((float)sample((x + .5) / fixture.Width, (y + .5) / fixture.Height));
        return Hash(buffer.ToArray());
    }
}
