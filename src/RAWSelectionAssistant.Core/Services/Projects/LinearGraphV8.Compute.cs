using System.Numerics;
using RAWSelectionAssistant.Core.Services.Color;

namespace RAWSelectionAssistant.Core.Services.Projects;

/// <summary>Same compiled PV8 float coefficients as CPU. Extended linear D50 document in/out, no ICC conversion.</summary>
public sealed record LinearGraphComputePlan(ReadOnlyMemory<float> Parameters, int Operations, int Slots);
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
    public static bool TryExecute(LinearGraphV8 graph,ReadOnlyMemory<float> input,CancellationToken token,out float[]? output)
    {
        output=null;token.ThrowIfCancellationRequested();
        ILinearGraphComputeBackend? backend;lock(Gate)backend=current;
        if(backend is null||input.Length<65536*3||graph.ComputePlan is not {} plan)return false;
        try
        {
            var result=backend.Execute(plan,input,token,out _);
            token.ThrowIfCancellationRequested();
            if(result.Length!=input.Length)throw new InvalidDataException("PV8 compute size mismatch");
            for(int i=0;i<result.Length;i++)if(!float.IsFinite(result[i]))throw new InvalidDataException($"PV8 compute nonfinite channel {i}");
            output=result;return true;
        }
        catch(OperationCanceledException){throw;}
        catch(Exception ex) when(ex is not StackOverflowException)
        {
            // Retry CPU from the untouched document samples, never from GPU working-space/intermediate output.
            return false;
        }
    }
}

public sealed partial class LinearGraphV8
{
    public LinearGraphComputePlan? ComputePlan {get;}
    private LinearGraphComputePlan? BuildComputePlan()
    {
        if(ops.Length is 0 or >32)return null;
        foreach(var op in ops)
        {
            var n=op.Node;
            if(n.Type is not (ColorStudioNodeType.BasicTone or ColorStudioNodeType.WhiteBalance or ColorStudioNodeType.GraphMix)||!Supported(n)||n.LocalMask is not null||n.NumericParameters.GetValueOrDefault("keyVersion")!=0||n.NumericParameters.GetValueOrDefault("keyHueOn")!=0||n.NumericParameters.GetValueOrDefault("keyYOn")!=0)return null;
            // Initial admitted subset. CPU-only controls must never be silently omitted.
            if(n.NumericParameters.Any(p=>p.Value!=0&&p.Key is not ("exposure" or "contrast" or "temperature" or "tint" or "keyHue" or "keyRadius" or "keySoft" or "keyLow" or "keyHigh" or "keyFeather")))return null;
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
            Put(values,at+10,op.white);values[at+19]=op.white.HasValue?1:0;
        }
        return new(values,ops.Length,Slots);
    }
}
