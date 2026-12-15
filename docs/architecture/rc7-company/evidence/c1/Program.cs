using System.Runtime.InteropServices;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;

var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, WriteIndented = true };
var spec = JsonSerializer.Deserialize<ProbeInput>(File.ReadAllText(args[0]), options)!;
var output = args[1];
if (Directory.Exists(output)) throw new IOException("Use a new output directory.");
Directory.CreateDirectory(output);
var metadata = typeof(ColorStudioToolProcessor).Assembly.GetName();
var source = Path.GetDirectoryName(Path.GetFullPath(args[0]))!;
foreach (var input in spec.Inputs)
{
    var bytes = File.ReadAllBytes(Path.Combine(source, input.File));
    var rgb = MemoryMarshal.Cast<byte, float>(bytes.AsSpan()).ToArray();
    using var image = new HighBitDepthImageBuffer(input.Width, input.Height, rgb, input.Depth, "sRGB", 1);
    foreach (var action in spec.Actions)
    {
        if (action.Inputs is not null && !action.Inputs.Contains(input.Id)) continue;
        var node = new ColorAdjustmentStackNode(Guid.NewGuid(), Enum.Parse<ColorStudioNodeType>(action.Type), action.Id, NumericParameters: action.Parameters);
        using var result = ColorStudioToolProcessor.Apply(image, node);
        using var stream = File.Create(Path.Combine(output, $"{input.Id}-{action.Id}.f32"));
        stream.Write(MemoryMarshal.AsBytes(result.Rgb32.Span));
    }
}
Console.WriteLine(metadata.FullName);

record ProbeInput(Input[] Inputs, Action[] Actions);
record Input(string Id, string File, int Width, int Height, string Depth);
record Action(string Id, string Type, Dictionary<string, double> Parameters, string[]? Inputs = null);
