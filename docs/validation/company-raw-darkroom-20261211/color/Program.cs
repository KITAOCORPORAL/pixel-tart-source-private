using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.ColorValidation;

// Probe real Core entry points. All expected values are computed outside this process.
var conversions = new List<object>();
var adaptation = new List<object>();
var vectors = new ColorVector3[]
{
    new(0,0,0), new(.18,.18,.18), new(1,1,1), new(1,0,0), new(0,1,0), new(0,0,1), new(-.07,.23,1.35)
};
static double[] Components(ColorVector3 value) => [value.X, value.Y, value.Z];
static double[][] Matrix(ColorMatrix3x3 matrix) =>
    [[matrix.M11, matrix.M12, matrix.M13], [matrix.M21, matrix.M22, matrix.M23], [matrix.M31, matrix.M32, matrix.M33]];
var spaces = LinearRgbColorScience.SupportedSpaces.ToArray();
foreach (var source in spaces)
{
    foreach (var destination in spaces)
    {
        var cat = LinearRgbColorScience.ChromaticAdaptation(source.WhiteX, source.WhiteY, destination.WhiteX, destination.WhiteY);
        adaptation.Add(new { source=source.Id.ToString(), destination=destination.Id.ToString(), matrix=Matrix(cat) });
        var conditions = new ObservationConditions(source.DisplayName, source.WhiteX, source.WhiteY, 2, null, "Numerical validation");
        foreach (var input in vectors)
        {
            var actual = LinearRgbColorScience.Convert(input, source.Id, destination.Id);
            conversions.Add(new { source=source.Id.ToString(), destination=destination.Id.ToString(), rgb=Components(input),
                output=Components(actual), roundTrip=Components(LinearRgbColorScience.Convert(actual, destination.Id, source.Id)) });
        }
        // Separately invoke the existing chart consumer at a coloured Lab patch.
        var patch = new ReferencePatch(1, "A1", ReferenceEncoding.Lab, new(50,32,-27));
        var chartRgb = ReferenceColorValidation.ToLinearRgb(patch, conditions, destination.Id);
        adaptation.Add(new { source=source.Id.ToString(), destination=destination.Id.ToString(), patchRgb=Components(chartRgb) });
    }
}
var definitions = spaces.Select(space => new { name=space.Id.ToString(), xy=new[] {space.WhiteX,space.WhiteY},
    toXyz=Matrix(space.ToXyz), fromXyz=Matrix(space.FromXyz) });
Console.WriteLine(JsonSerializer.Serialize(new { definitions, adaptation, conversions }));
