using System.Buffers.Binary;
using RAWSelectionAssistant.Core.Services.Color;

namespace RAWSelectionAssistant.Core.Services.Projects;

/// <summary>Borrow the immutable master and retain at most 16 processed rows across all workers.</summary>
internal sealed class HighPrecisionExportRows : IDisposable
{
    private readonly HighBitDepthImageBuffer source;
    private readonly ColorAdjustmentStackNode[] nodes;
    private readonly CancellationToken token;
    private const int RowsPerBatch = 16;
    private readonly HighBitDepthImageBuffer?[] strips;
    private readonly int rowsPerStrip;
    private readonly ParallelOptions parallel;
    private int batchStart = -RowsPerBatch;

    private HighPrecisionExportRows(HighBitDepthImageBuffer source, ColorAdjustmentStackNode[] nodes, CancellationToken token)
    {
        this.source = source;
        this.nodes = nodes;
        this.token = token;
        // Split the existing 16-row budget between workers, never the RAW decode or
        // TIFF stream. Only a single, pointwise BasicTone layer qualifies. The same
        // ApplyPointEffect and quantizer are used for serial and parallel batches.
        var split = nodes is [{ Type: ColorStudioNodeType.BasicTone }] && source.Width >= 512 &&
                    source.Height >= RowsPerBatch && Environment.ProcessorCount >= 2;
        strips = new HighBitDepthImageBuffer?[split ? 4 : 1];
        rowsPerStrip = RowsPerBatch / strips.Length;
        parallel = new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = strips.Length };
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
            if (y < batchStart || y >= batchStart + RowsPerBatch) RenderBatch(y);
            var localY = y - batchStart;
            var strip = strips[localY / rowsPerStrip]!;
            row = strip.Rgb32.Span.Slice(localY % rowsPerStrip * width, width);
        }
        // Same rounding and byte order as TiffExport.WriteRgb48.
        for (var i = 0; i < row.Length; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(destination.Span.Slice(i * 2, 2),
                (ushort)Math.Clamp(Math.Round(row[i] * 65535), 0, 65535));
    }

    private void RenderBatch(int y)
    {
        ReleaseBatch();
        int count = (Math.Min(RowsPerBatch, source.Height - y) + rowsPerStrip - 1) / rowsPerStrip;
        void Fill(int index)
        {
            int start = y + index * rowsPerStrip;
            strips[index] = RenderStrip(start, Math.Min(rowsPerStrip, source.Height - start));
        }
        try
        {
            if (count == 1) Fill(0);
            else Parallel.For(0, count, parallel, Fill);
            batchStart = y;
        }
        catch (AggregateException error)
        {
            // Parallel.For has joined all workers. Keep the existing exporter's
            // exception contract for invalid samples and resource-budget failures.
            ReleaseBatch();
            token.ThrowIfCancellationRequested();
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error.Flatten().InnerExceptions[0]);
        }
        catch { ReleaseBatch(); throw; }
    }

    private void ReleaseBatch()
    {
        batchStart = -RowsPerBatch;
        for (int i = 0; i < strips.Length; ++i)
        {
            strips[i]?.Dispose();
            strips[i] = null;
        }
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

    public void Dispose() => ReleaseBatch();
}
