using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PixelTart.MatchV4.Dx12;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Services;

if (args.Length != 3 || File.Exists(args[2])) throw new ArgumentException("Target, reference and fresh JSON required.");
var sw = Stopwatch.StartNew();
var gpu = new Dx12ColorMatchComputeBackend();
if (!gpu.IsAvailable) throw new InvalidOperationException(gpu.Capability.FailureReason);
var deviceMs = sw.Elapsed.TotalMilliseconds;
var decoder = new RawMatchTiff16ProductPipeline(new LibRawDecoder());
var master = await decoder.DecodeFrozenMasterAsync(args[0]);
using var owner = master.Image;
using var reference = await decoder.DecodeViewingProxyAsync(args[1], 320);
using var referenceFile = File.OpenRead(args[1]);
var referenceHash = Convert.ToHexString(SHA256.HashData(referenceFile));
var settings = new ReferenceMatchV4Settings(MaximumRepresentativeSamples: 256, SinkhornIterations: 24, TileSize: 512);
var analysis = new MatchV4BackendResolver().Executor.Resolve(master, reference, referenceHash, settings);
var transform = analysis.Transform.WithExecution(.72, false);
sw.Restart();
using var timer = new CancellationTokenSource(TimeSpan.FromMinutes(3));
var result = await ((IMatchV4PixelBackend)gpu).ExecuteAsync(owner, transform, timer.Token);
using var output = result.Pixels;
var pixelWallMs = sw.Elapsed.TotalMilliseconds;
var hash = Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(output.Rgb32.Span)));
sw.Restart();
var bitmap = RawDisplayBitmapAdapter.ToBitmap(output.ToVisualRgb24());
var bitmapMs = sw.Elapsed.TotalMilliseconds;
if (!bitmap.IsFrozen || bitmap.PixelWidth != output.Width || bitmap.PixelHeight != output.Height) throw new InvalidDataException("Full bitmap mismatch");
await master.ValidateSourceAsync();
var data = new { deviceMs, gpu.Capability.AdapterName, master.SourceSha256, referenceHash, transform.TransformHash, output.Width, output.Height,
    output.WorkingColorSpace, output.Orientation, hash, result.TileCount, pixelWallMs, classificationMs = result.ClassificationTime.TotalMilliseconds,
    uploadMs = result.UploadTime.TotalMilliseconds, computeMs = result.ComputeTime.TotalMilliseconds, readbackMs = result.ReadbackTime.TotalMilliseconds,
    bitmapMs, throughBitmapMs = pixelWallMs + bitmapMs };
File.WriteAllText(args[2], JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
