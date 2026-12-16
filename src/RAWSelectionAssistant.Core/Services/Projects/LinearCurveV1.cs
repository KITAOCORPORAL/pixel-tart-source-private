using System.Numerics;
using Point = RAWSelectionAssistant.Core.Services.Projects.ColorStudioToolProcessor.CurvePoint;

namespace RAWSelectionAssistant.Core.Services.Projects;

/// <summary>PV8 only. Square-root editor coordinates cover four times scene white.
/// Outside the editable range preserve the residual, including negative channels.</summary>
public sealed class LinearCurveV1
{
    public const string VersionKey = "pv8Curve";
    public const int Version = 1;
    public const double WhitePosition = .5;
    public static double MiddleGrayPosition => Math.Sqrt(.18 / 4);
    private static readonly string[] Channels = ["rgb", "r", "g", "b", "y"];
    private readonly Spline? master, red, green, blue, luminance;

    public static bool Valid(ColorAdjustmentStackNode node)
    {
        var p = node.NumericParameters;
        if (node.Type != ColorStudioNodeType.Curve || p.GetValueOrDefault(VersionKey) != Version) return false;
        var expected = 1;
        foreach (var channel in Channels)
        {
            if (!p.TryGetValue(channel + "_count", out var count)) continue;
            if (count is < 2 or > 16 || count != Math.Truncate(count)) return false;
            double previous = -1;
            for (var i = 0; i < count; i++)
            {
                if (!p.TryGetValue($"{channel}_x{i}", out var x) || !p.TryGetValue($"{channel}_y{i}", out var y)
                    || !double.IsFinite(x) || !double.IsFinite(y) || x is < 0 or > 1 || y is < 0 or > 1
                    || x - previous < 1e-6 || i == 0 && x != 0 || i == count - 1 && x != 1) return false;
                previous = x;
            }
            expected += 1 + 2 * (int)count;
        }
        // Missing points and orphan controls must not be interpreted as default coordinates.
        return p.Keys.Count(key => !key.StartsWith("key", StringComparison.Ordinal)) == expected;
    }

    public LinearCurveV1(ColorAdjustmentStackNode node)
    {
        if (!Valid(node)) throw new InvalidDataException("线性曲线的版本、通道或控制点无效。");
        Spline? Compile(string channel)
        {
            if (!node.NumericParameters.ContainsKey(channel + "_count")) return null;
            var points = ColorStudioToolProcessor.ReadCurve(node, channel);
            return points.All(p => p.X == p.Y) ? null : new Spline(points);
        }
        master = Compile("rgb"); red = Compile("r"); green = Compile("g"); blue = Compile("b");
        luminance = Compile("y");
    }

    public Vector3 Apply(Vector3 value, Vector3 weights)
    {
        if (master != null) value = new(master.Map(value.X), master.Map(value.Y), master.Map(value.Z));
        if (red != null) value.X = red.Map(value.X);
        if (green != null) value.Y = green.Map(value.Y);
        if (blue != null) value.Z = blue.Map(value.Z);
        if (luminance != null)
        {
            var y = Vector3.Dot(weights, value);
            value += new Vector3(luminance.Map(y) - y);
        }
        return value;
    }

    // Same endpoint secants and harmonic interior tangents as the existing WPF curve editor.
    // Build the bounded cubic once rather than calculating slopes in the pixel loop.
    private sealed class Spline
    {
        private readonly record struct Segment(double Start, double End, double A, double B, double C, double D);
        private readonly Segment[] segments;
        public Spline(IReadOnlyList<Point> p)
        {
            segments = new Segment[p.Count - 1];
            double Secant(int i) => (p[i + 1].Y - p[i].Y) / (p[i + 1].X - p[i].X);
            double Tangent(int i)
            {
                if (i == 0 || i == segments.Length) return Secant(i == 0 ? 0 : i - 1);
                var left = Secant(i - 1); var right = Secant(i);
                if (left * right <= 0) return 0;
                var h = p[i].X - p[i - 1].X; var k = p[i + 1].X - p[i].X;
                return 3 * (h + k) / ((h + 2 * k) / left + (2 * h + k) / right);
            }
            for (var i = 0; i < segments.Length; i++)
            {
                double width = p[i + 1].X - p[i].X, delta = p[i + 1].Y - p[i].Y;
                double start = width * Tangent(i), end = width * Tangent(i + 1);
                segments[i] = new(p[i].X, p[i + 1].X, p[i].Y, start, 3 * delta - 2 * start - end, start + end - 2 * delta);
            }
        }
        public float Map(float v)
        {
            double bounded = Math.Clamp(v, 0, 4), x = Math.Sqrt(bounded * .25);
            int i = 0;
            while (i + 1 < segments.Length && x > segments[i].End) i++;
            ref readonly var s = ref segments[i];
            double t = (x - s.Start) / (s.End - s.Start);
            double y = s.A + t * (s.B + t * (s.C + t * s.D));
            return (float)(4 * y * y + (v - bounded));
        }
    }
}
