using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;

// Packed little-endian float32 samples come from a licensed decoded Sony RAW.
// Compare identical historical inputs in separate processes bound to each published Core.
var bytes = File.ReadAllBytes(args[0]);
var values = MemoryMarshal.Cast<byte, float>(bytes).ToArray();
using var source = new HighBitDepthImageBuffer(int.Parse(args[1]), int.Parse(args[2]), values);
var checks = new List<object>();
foreach (var (type, key, amount) in new[] {
    (ColorStudioNodeType.BasicTone, "exposure", 1.25), (ColorStudioNodeType.BasicTone, "highlights", 60),
    (ColorStudioNodeType.BasicTone, "shadows", 60), (ColorStudioNodeType.WhiteBalance, "temperature", 30),
    (ColorStudioNodeType.Curve, "rgb_y2", .67), (ColorStudioNodeType.SkinTone, "hue_uniformity", 35) })
{
    var node = new ColorAdjustmentStackNode(Guid.NewGuid(), type, key, NumericParameters: new Dictionary<string, double> { [key] = amount });
    var valuesMs = new List<double>();
    string? hash = null;
    for (int i = 0; i < 6; i++)
    {
        long start = Stopwatch.GetTimestamp();
        using var rendered = ColorStudioToolProcessor.Apply(source, node);
        var duration = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (i > 0) valuesMs.Add(duration);
        var digest = Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(rendered.Rgb32.Span)));
        if (hash is not null && hash != digest) throw new InvalidDataException("Different samples in repeated render");
        hash = digest;
    }
    checks.Add(new { type = type.ToString(), key, amount, valuesMs, sha256 = hash });
}
var core = typeof(ColorStudioToolProcessor).Assembly;
File.WriteAllText(args[3], JsonSerializer.Serialize(new {
    sourceSha256=Convert.ToHexString(SHA256.HashData(bytes)), source.Width, source.Height,
    coreSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(core.Location))), checks
},new JsonSerializerOptions { WriteIndented = true }));
