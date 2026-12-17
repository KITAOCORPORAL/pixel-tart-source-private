using System.Numerics;
using RAWSelectionAssistant.Core.Services.Color;

namespace RAWSelectionAssistant.Core.Services.Projects;

/// <summary>Same compiled PV8 float coefficients as CPU. Extended linear D50 document in/out, no ICC conversion.</summary>
public sealed record LinearGraphComputePlan(ReadOnlyMemory<float> Parameters, int Operations, int Slots)
{
    // The original 20-float layout remains readable by V1 backends. Only a V2-aware
    // backend may consume tone controls in the unused white-balance matrix space.
    public bool ExtendedTone { get; init; }
}

public interface ILinearGraphPreviewPolicy
{
    bool Accept(LinearGraphComputePlan plan, int pixels);
}
public sealed record LinearGraphComputeTiming(string Backend, int Tiles, long PeakDeviceBytes,
    double UploadMs, double DispatchMs, double ReadbackMs, double TotalMs);
public interface ILinearGraphComputeBackend
{
    // Never mutate input or publish a partial result. Cancellation is not a request for CPU fallback.
    float[] Execute(LinearGraphComputePlan plan, ReadOnlyMemory<float> input, CancellationToken token,
        out LinearGraphComputeTiming timing);
}

/// <summary>Owner-scoped composition seam. Retiring a registration prevents new work; in-flight callers hold their backend.</summary>
public static class LinearGraphCompute
{
    private static readonly object Gate=new();
    private static ILinearGraphComputeBackend? current;
    private static long revision;
    public static IDisposable Register(ILinearGraphComputeBackend backend)
    {
        ArgumentNullException.ThrowIfNull(backend);
        lock(Gate){if(current is not null)throw new InvalidOperationException("PV8 compute already owned");current=backend;return new Owner(++revision);}
    }
    private sealed class Owner(long id):IDisposable
    {
        public void Dispose(){lock(Gate){if(id!=revision)return;current=null;revision++;}}
    }
    public static bool IsRegistered {get{lock(Gate)return current is not null;}}
    // Resolve the same backend for both staging admission and dispatch. A registration
    // change during geometry sampling cannot send V2 coefficients to a legacy backend.
    internal readonly record struct PreviewJob(ILinearGraphComputeBackend Backend, LinearGraphComputePlan Plan, int Pixels);
    internal static PreviewJob? Prepare(LinearGraphV8? graph, int pixels)
    {
        if (pixels < 65536 || graph?.PreviewComputePlan is not { } plan) return null;
        ILinearGraphComputeBackend? backend;
        lock (Gate) backend = current;
        if (backend == null) return null;
        if (backend is ILinearGraphPreviewPolicy policy)
        {
            try { if (!policy.Accept(plan, pixels)) return null; }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { return null; }
        }
        else if (plan.ExtendedTone) return null;
        return new(backend, plan, pixels);
    }

    public static bool TryExecute(LinearGraphV8 graph, ReadOnlyMemory<float> input, CancellationToken token, out float[]? output)
    {
        token.ThrowIfCancellationRequested();
        output = null;
        return input.Length % 3 == 0 && Prepare(graph, input.Length / 3) is { } job && TryExecute(job, input, token, out output);
    }

    internal static bool TryExecute(PreviewJob job, ReadOnlyMemory<float> input, CancellationToken token, out float[]? output)
    {
        output=null;token.ThrowIfCancellationRequested();
        if (input.Length != 3 * job.Pixels) return false;
        try
        {
            var result=job.Backend.Execute(job.Plan,input,token,out _);
            token.ThrowIfCancellationRequested();
            if(result.Length!=input.Length)throw new InvalidDataException("PV8 compute size mismatch");
            for(int i=0;i<result.Length;i++)if(!float.IsFinite(result[i]))throw new InvalidDataException($"PV8 compute nonfinite channel {i}");
            output=result;return true;
        }
        catch(OperationCanceledException){throw;}
        catch(Exception ex) when(ex is not StackOverflowException)
        {
            token.ThrowIfCancellationRequested();
            // Retry CPU from the untouched document samples, never from GPU working-space/intermediate output.
            return false;
        }
    }
}

public sealed partial class LinearGraphV8
{
    public LinearGraphComputePlan? PreviewComputePlan { get; }
    public LinearGraphComputePlan? ComputePlan => PreviewComputePlan is { ExtendedTone: false } plan ? plan : null;
    private LinearGraphComputePlan? BuildComputePlan()
    {
        if(ops.Length is 0 or >32)return null;
        bool extendedTone = false;
        foreach(var op in ops)
        {
            var n=op.Node;
            if(n.Type is not (ColorStudioNodeType.BasicTone or ColorStudioNodeType.WhiteBalance or ColorStudioNodeType.GraphMix)||!Supported(n)||n.LocalMask is not null||n.NumericParameters.GetValueOrDefault("keyVersion")!=0||n.NumericParameters.GetValueOrDefault("keyHueOn")!=0||n.NumericParameters.GetValueOrDefault("keyYOn")!=0)return null;
            // Initial admitted subset. CPU-only controls must never be silently omitted.
            if(n.NumericParameters.Any(p=>p.Value!=0&&p.Key is not ("exposure" or "contrast" or "highlights" or "shadows" or "whites" or "blacks" or "saturation" or "temperature" or "tint" or "keyHue" or "keyRadius" or "keySoft" or "keyLow" or "keyHigh" or "keyFeather")))return null;
        }
        // Header: enter matrix(9), leave matrix(9), group, enter-enabled, leave-enabled.
        // Per operation: input/layer/type/blend/strength/exposure/contrast, luma(3), white(9), white-enabled.
        var values=new float[21+ops.Length*20];
        static void Put(float[] a,int i,Matrix? m)
        {var v=m??new Matrix(Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ);a[i]=v.R.X;a[i+1]=v.R.Y;a[i+2]=v.R.Z;a[i+3]=v.G.X;a[i+4]=v.G.Y;a[i+5]=v.G.Z;a[i+6]=v.B.X;a[i+7]=v.B.Y;a[i+8]=v.B.Z;}
        Put(values,0,enter);Put(values,9,leave);values[18]=group;values[19]=enter.HasValue?1:0;values[20]=leave.HasValue?1:0;
        for(int i=0;i<ops.Length;i++)
        {
            var op=ops[i];int at=21+i*20;
            values[at]=op.Input;values[at+1]=op.Layer;values[at+2]=(int)op.Node.Type;values[at+3]=(int)op.Node.Blend;
            values[at+4]=op.strength;values[at+5]=op.exposure;values[at+6]=op.contrast;
            values[at+7]=op.luma.X;values[at+8]=op.luma.Y;values[at+9]=op.luma.Z;
            if (op.highlights != 0 || op.shadows != 0 || op.whites != 0 || op.blacks != 0 || op.saturation != 0)
            {
                if (op.Node.Type != ColorStudioNodeType.BasicTone || op.white.HasValue || op.Layer >= 0) return null;
                extendedTone = true;
                values[at+10]=op.highlights; values[at+11]=op.shadows;
                values[at+12]=op.whites; values[at+13]=op.blacks; values[at+14]=op.saturation;
                values[at+19]=-1; // No white matrix. CPU Op supplies these coefficients unchanged.
            }
            else { Put(values,at+10,op.white);values[at+19]=op.white.HasValue?1:0; }
        }
        return new(values,ops.Length,Slots) { ExtendedTone = extendedTone };
    }
}
