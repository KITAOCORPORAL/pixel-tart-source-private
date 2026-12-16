namespace RAWSelectionAssistant.Core.Services.Projects;

/// <summary>Bounded display overlay only. Exact V1 mask sampling with at most four workers.</summary>
public static class StudioMaskRaster
{
    public static byte[] Alpha(StudioLocalMask mask, double aspect, int width, int height,
        CancellationToken token = default, Func<double, double, (double X, double Y, bool Valid)>? map = null)
    {
        if (width < 1 || height < 1 || width > 768 || height > 768)
            throw new ArgumentOutOfRangeException(nameof(width));
        if (!double.IsFinite(aspect) || aspect <= 0) throw new ArgumentOutOfRangeException(nameof(aspect));
        return mask.RenderOverlay(aspect, width, height, token, map);
    }
}

public sealed partial record StudioLocalMask
{
    private const int TileSide = 16;

    // Scratch lives only for the lifetime of a parallel worker. No full-size coordinate
    // map, per-pixel stroke lists or mask-version cache survives a frame.
    private sealed class OverlayTile(int strokeCount)
    {
        public readonly (double X, double Y, int Offset)[] Points = new (double, double, int)[TileSide * TileSide];
        public readonly StrokeIndex[] Candidates = new StrokeIndex[strokeCount];
    }

    internal byte[] RenderOverlay(double aspect, int width, int height, CancellationToken token,
        Func<double, double, (double X, double Y, bool Valid)>? map)
    {
        token.ThrowIfCancellationRequested();
        var sx = aspect >= 1 ? aspect : 1;
        var sy = aspect >= 1 ? 1 : 1 / aspect;
        var prepared = new StrokeIndex[Strokes.Count];
        for (int i = 0; i < prepared.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            prepared[i] = new StrokeIndex(Strokes[i], sx, sy, token);
        }
        var result = new byte[width * height * 4];
        var columns = (width + TileSide - 1) / TileSide;
        var rows = (height + TileSide - 1) / TileSide;
        var options = new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = 4 };
        Parallel.For(0, rows * columns, options, () => new OverlayTile(prepared.Length), (index, _, tile) =>
        {
            token.ThrowIfCancellationRequested();
            int x0 = index % columns * TileSide, y0 = index / columns * TileSide;
            int x1 = Math.Min(x0 + TileSide, width), y1 = Math.Min(y0 + TileSide, height);
            double left = double.PositiveInfinity, top = double.PositiveInfinity;
            double right = double.NegativeInfinity, bottom = double.NegativeInfinity;
            int count = 0;
            // A crop, rotation or nonlinear mapping cannot be inferred from four corners.
            // Invalid paper/background locations stay transparent even for inverted masks.
            for (int y = y0; y < y1; y++)
            {
                token.ThrowIfCancellationRequested();
                for (int x = x0; x < x1; x++)
                {
                    double u = (x + .5) / width, v = (y + .5) / height;
                    if (map is not null)
                    {
                        var point = map(u, v);
                        if (!point.Valid) continue;
                        u = point.X;
                        v = point.Y;
                    }
                    u *= sx;
                    v *= sy;
                    tile.Points[count++] = (u, v, (y * width + x) * 4);
                    left = Math.Min(left, u);
                    right = Math.Max(right, u);
                    top = Math.Min(top, v);
                    bottom = Math.Max(bottom, v);
                }
            }
            if (count == 0) return tile;
            bool finite = double.IsFinite(left) && double.IsFinite(right) && double.IsFinite(top) && double.IsFinite(bottom);
            int retained = 0;
            foreach (var stroke in prepared)
                if (!finite || stroke.MayCover(left, right, top, bottom))
                    tile.Candidates[retained++] = stroke;
            if (retained == 0 && !Inverted) return tile;
            var candidates = tile.Candidates.AsSpan(0, retained);
            for (int i = 0; i < count; i++)
            {
                if ((i & 15) == 0) token.ThrowIfCancellationRequested();
                var (x, y, offset) = tile.Points[i];
                var a = (byte)Math.Clamp(Math.Round(Sample(candidates, x, y) * 128), 0, 128);
                result[offset + 2] = result[offset + 3] = a;
            }
            return tile;
        }, _ => { });
        return result;
    }
}
