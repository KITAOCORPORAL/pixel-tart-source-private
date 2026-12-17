using ComputeSharp;
using System.Diagnostics;
using RAWSelectionAssistant.Core.Services.Projects;

namespace PixelTart.MatchV4.Dx12;

/// <summary>Pointwise PV8 subset. One upload/readback per chunk, all compatible DAG slots remain on device.</summary>
public sealed partial class Dx12LinearGraphBackend : ILinearGraphComputeBackend, ILinearGraphPreviewPolicy
{
    private readonly SemaphoreSlim gate=new(1,1);
    private readonly long maximumDeviceBytes;
    private readonly int maximumPixels;
    public Dx12LinearGraphBackend(long maximumDeviceBytes=64L<<20,int maximumPixels=262144)
    {
        if(maximumDeviceBytes<1<<20||maximumDeviceBytes>256L<<20||maximumPixels<256)throw new ArgumentOutOfRangeException();
        this.maximumDeviceBytes=maximumDeviceBytes;this.maximumPixels=maximumPixels;
    }
    // On the measured five-node graph a 320x213 preview costs more to stage
    // than it saves. Do not speculatively allocate an extra image for small views.
    // Direct Execute is still available for guarded operator and full-frame comparisons.
    public bool Accept(LinearGraphComputePlan plan, int pixels) => pixels is >= 196608 and <= 6553600;

    public float[] Execute(LinearGraphComputePlan plan,ReadOnlyMemory<float> input,CancellationToken token,out LinearGraphComputeTiming timing)
    {
        timing=new("DX12-PV8",0,0,0,0,0,0);token.ThrowIfCancellationRequested();
        if(plan.Operations is <1 or >32||plan.Slots!=plan.Operations+1||plan.Parameters.Length!=21+20*plan.Operations||input.IsEmpty||input.Length%3!=0)throw new NotSupportedException("Unsupported PV8 plan");
        gate.Wait(token);
        try
        {
            var wall=Stopwatch.StartNew();var device=GraphicsDevice.GetDefault();
            if(!device.IsHardwareAccelerated)throw new NotSupportedException("Hardware DX12 required");
            long budget=Math.Min(maximumDeviceBytes,Math.Max(1L<<20,(long)device.DedicatedMemorySize/32));
            int pixels=Math.Min(maximumPixels,(int)((budget-plan.Parameters.Length*4)/(12L*(plan.Slots+2))));
            if(pixels<256)throw new OutOfMemoryException("PV8 chunk budget too small");
            using var coefficients=device.AllocateReadOnlyBuffer(plan.Parameters.Span);
            var result=new float[input.Length];double upload=0,dispatch=0,readback=0;int tiles=0;long peak=0;
            // Allocate once per execution, including a partial last chunk. No cross-project
            // residency, no retained device handles when a dispatch fails or is cancelled.
            int capacity=Math.Min(pixels,input.Length/3);
            var clock=Stopwatch.StartNew();
            using var source=device.AllocateReadOnlyBuffer<float>(capacity*3);
            using var scratch=device.AllocateReadWriteBuffer<float>(checked(capacity*plan.Slots*3));
            using var output=device.AllocateReadWriteBuffer<float>(capacity*3);
            upload+=clock.Elapsed.TotalMilliseconds;
            for(int offset=0;offset<input.Length;)
            {
                token.ThrowIfCancellationRequested();int count=Math.Min(pixels,(input.Length-offset)/3);int length=count*3;
                clock.Restart();source.CopyFrom(input.Span.Slice(offset,length),0);upload+=clock.Elapsed.TotalMilliseconds;
                clock.Restart();device.For(count,new GraphShader(source,scratch,output,coefficients,plan.Operations,plan.Slots));dispatch+=clock.Elapsed.TotalMilliseconds;
                token.ThrowIfCancellationRequested();clock.Restart();output.CopyTo(result.AsSpan(offset,length),0);readback+=clock.Elapsed.TotalMilliseconds;
                token.ThrowIfCancellationRequested();offset+=length;tiles++;peak=Math.Max(peak,12L*count*(plan.Slots+2)+plan.Parameters.Length*4);
            }
            for(int i=0;i<result.Length;i++)if(!float.IsFinite(result[i]))throw new InvalidDataException($"Nonfinite PV8 GPU channel {i}");
            timing=new("DX12-PV8",tiles,peak,upload,dispatch,readback,wall.Elapsed.TotalMilliseconds);return result;
        }
        finally{gate.Release();}
    }
    [ThreadGroupSize(DefaultThreadGroupSizes.X)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct GraphShader(ReadOnlyBuffer<float> source,ReadWriteBuffer<float> scratch,
        ReadWriteBuffer<float> output,ReadOnlyBuffer<float> p,int operations,int slots):IComputeShader
    {
        private float3 Load(int thread,int slot){int at=(thread*slots+slot)*3;return new(scratch[at],scratch[at+1],scratch[at+2]);}
        private void Store(int thread,int slot,float3 v){int at=(thread*slots+slot)*3;scratch[at]=v.X;scratch[at+1]=v.Y;scratch[at+2]=v.Z;}
        private float3 Matrix(int at,float3 v)=>new(p[at]*v.X+p[at+1]*v.Y+p[at+2]*v.Z,p[at+3]*v.X+p[at+4]*v.Y+p[at+5]*v.Z,p[at+6]*v.X+p[at+7]*v.Y+p[at+8]*v.Z);
        public void Execute()
        {
            int pixel=ThreadIds.X*3;float3 document=new(source[pixel],source[pixel+1],source[pixel+2]);
            float3 first=p[19]!=0?Matrix(0,document):document;Store(ThreadIds.X,0,first);
            bool finite=Hlsl.IsFinite(document.X)&&Hlsl.IsFinite(document.Y)&&Hlsl.IsFinite(document.Z)&&Hlsl.IsFinite(first.X)&&Hlsl.IsFinite(first.Y)&&Hlsl.IsFinite(first.Z);
            for(int i=0;i<operations;i++)
            {
                int at=21+i*20;float3 input=Load(ThreadIds.X,(int)p[at]);float strength=p[at+4];float3 value=input;
                if(strength!=0)
                {
                    float3 effect;
                    if(p[at+1]>=0)effect=Load(ThreadIds.X,(int)p[at+1]);
                    else if(p[at+19]>0)effect=Matrix(at+10,input);
                    else
                    {
                        float gain=p[at+5];float lum=p[at+7]*input.X+p[at+8]*input.Y+p[at+9]*input.Z;
                        bool extended=p[at+19]<0;
                        if((p[at+6]!=0||extended)&&lum>0)
                        {
                            float ev=0;
                            if(p[at+6]!=0){float s=Hlsl.Log2(lum/.18f);ev=p[at+6]*s/Hlsl.Sqrt(1+s*s);}
                            if(extended)
                            {
                                float t=lum*lum;
                                ev+=p[at+11]*(.0324f/(t+.0324f))+p[at+10]*(t/(t+.5625f))
                                    +p[at+13]*(.0016f/(t+.0016f))+p[at+12]*(t/(t+1));
                            }
                            gain*=Hlsl.Pow(2,ev);
                        }
                        effect=extended?(input+p[at+14]*(input-lum))*gain:input*gain;
                    }
                    int blend=(int)p[at+3];float3 mixed=effect;
                    if(blend==1)mixed=input*effect;
                    else if(blend==2)mixed=1-(1-input)*(1-effect);
                    else if(blend==5)mixed=Hlsl.Min(input,effect);
                    else if(blend==6)mixed=Hlsl.Max(input,effect);
                    value=strength==1?mixed:input+(mixed-input)*strength;
                }
                finite=finite&&Hlsl.IsFinite(value.X)&&Hlsl.IsFinite(value.Y)&&Hlsl.IsFinite(value.Z);
                Store(ThreadIds.X,i+1,value);
            }
            float3 final=Load(ThreadIds.X,operations);
            if(final.X==first.X&&final.Y==first.Y&&final.Z==first.Z)final=document;
            else {if(p[18]!=1)final=first+(final-first)*p[18];if(p[20]!=0)final=Matrix(9,final);}
            if(!finite)final=new(Hlsl.AsFloat(0x7fc00000),Hlsl.AsFloat(0x7fc00000),Hlsl.AsFloat(0x7fc00000));
            output[pixel]=final.X;output[pixel+1]=final.Y;output[pixel+2]=final.Z;
        }
    }
}
