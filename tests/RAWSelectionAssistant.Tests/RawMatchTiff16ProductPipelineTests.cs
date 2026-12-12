using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.AssetLibrary.VisualAnalysis;
using RAWSelectionAssistant.Core.Services.Export;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class RawMatchTiff16ProductPipelineTests
{
    [TestMethod]
    public async Task NativeUprightMasterSkipsTheManagedRgb48CopyOnSonyRaw()
    {
        var fixtureRoot = Environment.GetEnvironmentVariable("KITAO_SONY_UPRIGHT_RAW_FIXTURES");
        if (string.IsNullOrWhiteSpace(fixtureRoot))
        {
            Assert.Inconclusive("Set the authorized Sony RAW fixture root containing A/FRAME.ARW and B/FRAME.ARW.");
            return;
        }

        var native = new LibRawDecoder();
        var oldDecoder = new BufferedLibRawDecoder(native);
        var oldPipeline = new RawMatchTiff16ProductPipeline(oldDecoder);
        var directPipeline = new RawMatchTiff16ProductPipeline(native);
        foreach (var (label, originalOrientation) in new[] { ("A", 1), ("B", 8) })
        {
            var input = Path.Combine(fixtureRoot, label, "FRAME.ARW");
            string expectedHash;
            long bufferedBytes;
            int width, height;
            RawImageMetadata? metadata;
            var started = GC.GetTotalAllocatedBytes(precise: true);
            var buffered = await oldPipeline.DecodeUprightFrozenMasterAsync(input);
            bufferedBytes = GC.GetTotalAllocatedBytes(precise: true) - started;
            Assert.AreEqual((ushort)originalOrientation, oldDecoder.Metadata!.Orientation);
            using (var pixels = buffered.Image)
            {
                expectedHash = PixelHash(buffered);
                (width, height, metadata) = (pixels.Width, pixels.Height, pixels.Metadata);
            }

            started = GC.GetTotalAllocatedBytes(precise: true);
            var direct = await directPipeline.DecodeUprightFrozenMasterAsync(input);
            var directBytes = GC.GetTotalAllocatedBytes(precise: true) - started;
            using var directPixels = direct.Image;
            Assert.AreEqual(buffered.SourceSha256, direct.SourceSha256);
            Assert.AreEqual(width, directPixels.Width);
            Assert.AreEqual(height, directPixels.Height);
            Assert.AreEqual(metadata, directPixels.Metadata);
            Assert.AreEqual((ushort)1, directPixels.Orientation);
            Assert.AreEqual(expectedHash, PixelHash(direct));

            var removedCopy = (long)width * height * 3 * sizeof(ushort);
            Assert.IsGreaterThan(removedCopy - 4 * 1024 * 1024, bufferedBytes - directBytes);
            Console.WriteLine($"{label}: orientation {originalOrientation}, {width}x{height}, RGB32 {expectedHash}, managed bytes {bufferedBytes} -> {directBytes}, RGB48 copy {removedCopy}");
        }

        static string PixelHash(FrozenRawMaster master) =>
            Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(master.Image.Rgb32.Span)));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(8)]
    public async Task UprightMasterMatchesSeparateNormalizationAndReusesOneDecode(int orientation)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(root.FullName, "test.arw");
            await File.WriteAllTextAsync(path, "source for test decoder");
            var decoder = new FakeDecoder(Height: 5, Orientation: (ushort)orientation);
            var pipeline = new RawMatchTiff16ProductPipeline(decoder);
            var stored = await pipeline.DecodeFrozenMasterAsync(path);
            using var storedImage = stored.Image;
            using var expected = RawImageOrientation.NormalizePixels(storedImage);
            var upright = await pipeline.DecodeUprightFrozenMasterAsync(path);
            using var image = upright.Image;

            Assert.AreEqual(stored.SourceSha256, upright.SourceSha256);
            Assert.AreEqual(stored.SourcePath, upright.SourcePath);
            Assert.AreNotEqual(Guid.Empty, upright.DecodeGenerationId);
            Assert.AreEqual(expected.Width, image.Width);
            Assert.AreEqual(expected.Height, image.Height);
            Assert.AreEqual((ushort)1, image.Orientation);
            Assert.AreEqual(expected.Metadata, image.Metadata);
            Assert.AreEqual(expected.SourceBitDepth, image.SourceBitDepth);
            Assert.AreEqual(expected.WorkingColorSpace, image.WorkingColorSpace);
            CollectionAssert.AreEqual(expected.Rgb32.ToArray(), image.Rgb32.ToArray());

            var output = Path.Combine(root.FullName, "upright.tif");
            await pipeline.ExportAsync(upright, output, null, null);
            Assert.AreEqual(2, decoder.DecodeCount, "The legacy control and upright master require exactly one decode each.");
            Assert.IsTrue(decoder.AllProfessional);
            using var tiff = File.OpenRead(output);
            var result = TiffReadBack.Read(tiff);
            Assert.AreEqual((ushort)1, result.Orientation);
            CollectionAssert.AreEqual(expected.ToRgb48(), result.Rgb48Samples.ToArray());
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(1.25)]
    [DataRow(-1.50)]
    public async Task NeutralAndExposureTiffMatchTheFullRendererAcrossStripBoundaries(double exposure)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(root.FullName, "test.arw");
            await File.WriteAllTextAsync(path, "source for test decoder");
            var decoder = new FakeDecoder(Height: 37);
            var pipeline = new RawMatchTiff16ProductPipeline(decoder);
            var master = await pipeline.DecodeFrozenMasterAsync(path);
            using var input = master.Image;
            ColorAdjustmentStack? stack = exposure == 0 ? null : new([new(Guid.NewGuid(), ColorStudioNodeType.BasicTone,
                "曝光", NumericParameters: new Dictionary<string, double> { ["exposure"] = exposure })]);
            using var full = pipeline.Render(input, null, stack).ProcessingPixels!;
            var output = Path.Combine(root.FullName, "delivery.tif");
            await pipeline.ExportAsync(master, output, null, stack);
            using var expected = new MemoryStream();
            TiffExport.WriteRgb48(expected, full, new(Software: "光镜", Orientation: input.Orientation));
            CollectionAssert.AreEqual(expected.ToArray(), await File.ReadAllBytesAsync(output));
            Assert.AreEqual(1, decoder.DecodeCount);
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    [DataRow(1.25, 16)]
    [DataRow(-1.5, 37)]
    [DataRow(1.25, 47)]
    public async Task ExposureBatchesPreserveFullTiffAndRejectInvalidInput(double exposure, int height)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            const int width = 521;
            string source = Path.Combine(root.FullName, "test.arw"), output = Path.Combine(root.FullName, "out.tif");
            await File.WriteAllTextAsync(source, "isolated frozen master");
            var data = Enumerable.Range(0, width * height * 3).Select(i => ((i * 197) & 65535) / 65535f).ToArray();
            using var input = new RAWSelectionAssistant.Core.Services.Color.HighBitDepthImageBuffer(width, height, data, "16", orientation: 8);
            var master = new FrozenRawMaster(source, Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(source))), Guid.NewGuid(), input);
            var decoder = new FakeDecoder();
            var pipeline = new RawMatchTiff16ProductPipeline(decoder);
            var stack = new ColorAdjustmentStack([new(Guid.NewGuid(), ColorStudioNodeType.BasicTone, "曝光",
                NumericParameters: new Dictionary<string, double> { ["exposure"] = exposure, ["highlights"] = -30 })]);
            using var full = pipeline.Render(input, null, stack).ProcessingPixels!;
            using var expected = new MemoryStream();
            TiffExport.WriteRgb48(expected, full, new(Software: "光镜", Orientation: input.Orientation));
            await pipeline.ExportAsync(master, output, null, stack);
            CollectionAssert.AreEqual(expected.ToArray(), await File.ReadAllBytesAsync(output));
            Assert.AreEqual(0, decoder.DecodeCount);

            var invalid = Path.Combine(root.FullName, "invalid.tif");
            data[width * 3 * 9] = float.NaN;
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => pipeline.ExportAsync(master, invalid, null, stack));
            Assert.IsFalse(File.Exists(invalid));
            Assert.IsEmpty(Directory.GetFiles(root.FullName, "*.tmp"));
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public async Task ProfessionalDecodeMatchPreviewAndAtomicTiffShareFrozenState()
    {
        var root = Path.Combine(Path.GetTempPath(), "PixelTart-ProductRaw-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var input = Path.Combine(root, "synthetic.cr3");
            await File.WriteAllTextAsync(input, "repository-owned fake-decoder fixture");
            var decoder = new FakeDecoder(); var pipeline = new RawMatchTiff16ProductPipeline(decoder);
            var frozenMaster = await pipeline.DecodeFrozenMasterAsync(input);
            var master = frozenMaster.Image;
            Assert.AreEqual("16", master.SourceBitDepth);
            Assert.AreEqual("sRGB", master.WorkingColorSpace);
            Assert.AreEqual((ushort)6, master.Orientation);
            Assert.AreEqual("Test camera", master.Metadata?.CameraModel);
            Assert.AreEqual(32769 / 65535f, master.Rgb32.Span[0]);

            var referencePixels = new VisualPixelBuffer(8, 8, Enumerable.Repeat(new byte[] { 100, 180, 80 }, 64).SelectMany(x => x).ToArray());
            var analysis = VisualAnalysisEngine.Analyze(new(Guid.NewGuid(), "synthetic-reference", referencePixels));
            var look = new ReferenceLook(Guid.NewGuid(), "Synthetic", null,
                [new(Guid.NewGuid(), analysis.AssetId, "Reference", "synthetic", "synthetic", 1, analysis)],
                new(MatchStrength: 72, ToneStrength: 60, ColorStrength: 70), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
            var stack = new ColorAdjustmentStack([new(Guid.NewGuid(), ColorStudioNodeType.ReferenceMatch, "Match v3", true)]);
            var rendered = pipeline.Render(master, look, stack);
            Assert.IsNotNull(rendered.ProcessingPixels);
            Assert.AreEqual("16", rendered.ProcessingPixels.SourceBitDepth);
            var preview = rendered.Pixels;
            var destination = Path.Combine(root, "result.tif");
            await pipeline.ExportAsync(frozenMaster, destination, look, stack);
            Assert.AreEqual(1, decoder.DecodeCount); // the session-owned RAW master is reused for export
            Assert.IsTrue(decoder.AllProfessional);
            TiffReadBackResult readBack;
            using (var stream = File.OpenRead(destination)) readBack = TiffReadBack.Read(stream);
            Assert.AreEqual(8, readBack.Width); Assert.AreEqual(8, readBack.Height);
            Assert.AreEqual(16, readBack.BitsPerSample); Assert.AreEqual(3, readBack.SamplesPerPixel);
            Assert.AreEqual(6, readBack.Orientation);
            Assert.IsEmpty(readBack.IccProfile.ToArray()); // no fabricated color profile
            var errors = new double[8 * 8];
            for (var i = 0; i < errors.Length; i++)
            {
                var offset = i * 3;
                var a = OklabColorSpace.FromSrgb(new VisualRgb24(preview.Rgb24.Span[offset], preview.Rgb24.Span[offset + 1], preview.Rgb24.Span[offset + 2]));
                var b = OklabColorSpace.FromSrgb(readBack.Rgb48Samples.Span[offset] / 65535f, readBack.Rgb48Samples.Span[offset + 1] / 65535f, readBack.Rgb48Samples.Span[offset + 2] / 65535f);
                errors[i] = Math.Sqrt(Math.Pow(a.L - b.L, 2) + Math.Pow(a.A - b.A, 2) + Math.Pow(a.B - b.B, 2));
            }
            Array.Sort(errors);
            Assert.IsLessThanOrEqualTo(.003, errors.Average());
            Assert.IsLessThanOrEqualTo(.012, errors[^1]);
            Assert.IsLessThanOrEqualTo(.012, errors[(int)Math.Round((errors.Length - 1) * .95)]);
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public async Task FrozenMasterRejectsSourceMutationBeforeExport()
    {
        var root = Path.Combine(Path.GetTempPath(), "PixelTart-ProductRaw-Mutation-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var input = Path.Combine(root, "synthetic.cr3");
            var destination = Path.Combine(root, "result.tif");
            await File.WriteAllTextAsync(input, "original source");
            var decoder = new FakeDecoder();
            var pipeline = new RawMatchTiff16ProductPipeline(decoder);
            var master = await pipeline.DecodeFrozenMasterAsync(input);
            await File.WriteAllTextAsync(input, "changed source");

            await Assert.ThrowsExactlyAsync<IOException>(async () => await pipeline.ExportAsync(master, destination, null, null));
            Assert.AreEqual(1, decoder.DecodeCount);
            Assert.IsFalse(File.Exists(destination));
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public async Task EightBitFallbackCannotPretendToBeProfessionalTiff()
    {
        var root = Path.Combine(Path.GetTempPath(), "PixelTart-ProductRaw-Failure-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var destination = Path.Combine(root, "result.tif");
            var pipeline = new RawMatchTiff16ProductPipeline(new FakeDecoder(EightBit: true));
            await Assert.ThrowsExactlyAsync<RawDecodeException>(async () => await pipeline.ExportAsync(Path.Combine(root, "unsupported.raf"), destination, null, null));
            Assert.IsFalse(File.Exists(destination));
            Assert.IsEmpty(Directory.GetFiles(root, "*.tmp"));
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public async Task ExistingDestinationIsNotReplacedByProductExport()
    {
        var root = Path.Combine(Path.GetTempPath(), "PixelTart-Raw-NoOverwrite-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var destination = Path.Combine(root, "protected.tif");
            var source = Path.Combine(root, "source.cr3");
            await File.WriteAllTextAsync(source, "source fixture");
            await File.WriteAllTextAsync(destination, "previous successful user export");
            var pipeline = new RawMatchTiff16ProductPipeline(new FakeDecoder());
            await Assert.ThrowsExactlyAsync<IOException>(async () => await pipeline.ExportAsync(source, destination, null, null));
            Assert.AreEqual("previous successful user export", await File.ReadAllTextAsync(destination));
            Assert.IsEmpty(Directory.EnumerateFiles(root, "*.tmp", SearchOption.AllDirectories));
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public async Task HighPrecisionColorRangeWithoutSamplesIsExactIdentity()
    {
        var pipeline = new RawMatchTiff16ProductPipeline(new FakeDecoder());
        var master = await pipeline.DecodeMasterAsync("synthetic.nef");
        var stack = new ColorAdjustmentStack([new(Guid.NewGuid(), ColorStudioNodeType.ColorRange, "Color range")]);
        CollectionAssert.AreEqual(master.Rgb32.ToArray(), pipeline.Render(master, null, stack).ProcessingPixels!.Rgb32.ToArray());
    }

    private sealed class FakeDecoder(bool EightBit = false, int Height = 8, ushort Orientation = 6) : IRawDecoder
    {
        public int DecodeCount { get; private set; }
        public bool AllProfessional { get; private set; } = true;
        public RawDecoderCapability GetCapability() => throw new NotSupportedException();
        public Task<RawDecodedImage> DecodeAsync(string path, RawToJpegOptions options, CancellationToken token = default)
        {
            DecodeCount++;
            AllProfessional &= options.DecodeMode == RawDecodeMode.ProfessionalDecode && !options.AutoRotate;
            var meta = new RawImageMetadata("Test", "Test camera", null, Orientation, "sRGB");
            if (EightBit) return Task.FromResult(new RawDecodedImage(8, 8, 24, new byte[8 * 8 * 3], meta));
            var pixels = Enumerable.Range(0, 8 * Height).SelectMany(i => new ushort[] { (ushort)(32769 + i), 29123, 45127 }).ToArray();
            return Task.FromResult(RawDecodedImage.FromRgb48(8, Height, 48, pixels, meta));
        }
    }

    private sealed class BufferedLibRawDecoder(LibRawDecoder inner) : IRawDecoder
    {
        public RawDecoderCapability GetCapability() => inner.GetCapability();
        public RawImageMetadata? Metadata { get; private set; }

        public async Task<RawDecodedImage> DecodeAsync(string path, RawToJpegOptions options, CancellationToken token = default)
        {
            var image = await inner.DecodeAsync(path, options, token);
            Metadata = image.Metadata;
            return image;
        }
    }
}
