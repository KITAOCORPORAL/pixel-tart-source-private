using System.Buffers.Binary;
using RAWSelectionAssistant.Core.Services.Color;

namespace RAWSelectionAssistant.Core.Services.Projects;

/// <summary>Borrow the immutable master and retain at most one processed 16-row strip.</summary>
internal sealed class HighPrecisionExportRows : IDisposable
{
    private readonly HighBitDepthImageBuffer source;
    private readonly ColorAdjustmentStackNode[] nodes;
    private readonly CancellationToken token;
    private HighBitDepthImageBuffer? strip;
    private int stripStart;

    private HighPrecisionExportRows(HighBitDepthImageBuffer source, ColorAdjustmentStackNode[] nodes, CancellationToken token)
    {
        this.source = source;
        this.nodes = nodes;
        this.token = token;
    }

    public static HighPrecisionExportRows? TryCreate(HighBitDepthImageBuffer source, ColorAdjustmentStack stack, CancellationToken token)
    {
        var normalized = stack.Normalize();
        if (normalized.Graph is not null) return null;
        var nodes = normalized.Nodes.Where(node => node.Enabled).ToArray();
        if (!nodes.All(node => StudioLayerComposite.Identity(node) && node.Type is ColorStudioNodeType.BasicTone or ColorStudioNodeType.Preset))
            return null;
        return new(source, nodes, token);
    }

    public void FillRow(int y, Memory<byte> destination)
    {
        token.ThrowIfCancellationRequested();
        if ((uint)y >= (uint)source.Height || destination.Length != source.Width * 6)
            throw new ArgumentOutOfRangeException(nameof(y));
        var width = source.Width * 3;
        var row = source.Rgb32.Span.Slice(y * width, width);
        if (nodes.Length > 0)
        {
            if (strip is null || y < stripStart || y >= stripStart + strip.Height)
            {
                strip?.Dispose();
                strip = null;
                stripStart = y;
                strip = RenderStrip(y, Math.Min(16, source.Height - y));
            }
            row = strip.Rgb32.Span.Slice((y - stripStart) * width, width);
        }
        // Same rounding and byte order as TiffExport.WriteRgb48.
        for (var i = 0; i < row.Length; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(destination.Span.Slice(i * 2, 2),
                (ushort)Math.Clamp(Math.Round(row[i] * 65535), 0, 65535));
    }

    private HighBitDepthImageBuffer RenderStrip(int y, int rows)
    {
        var width = source.Width * 3;
        var copy = GraphPixelAllocation.Copy(source.Rgb32.Slice(y * width, rows * width));
        var current = new HighBitDepthImageBuffer(source.Width, rows, copy, source.SourceBitDepth, source.WorkingColorSpace, source.Orientation, source.Metadata);
        try
        {
            foreach (var node in nodes)
            {
                token.ThrowIfCancellationRequested();
                var next = ColorStudioRenderPipeline.ApplyPointEffect(current, node, token);
                current.Dispose();
                current = next;
            }
            return current;
        }
        catch { current.Dispose(); throw; }
    }

    public void Dispose() => strip?.Dispose();
}
