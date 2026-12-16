using System.Numerics;
namespace RAWSelectionAssistant.Core.Services.Projects;

/// <summary>Explicit PV8 qualifier v1. Linear working RGB H/S and declared primaries Y; smooth finite selection weights only.</summary>
public sealed class LinearQualifierV1
{
    private readonly Vector3 luma;
    private readonly bool hueOn,yOn,sOn,invert;
    private readonly float hue,radius,soft,low,high,feather,sLow,sHigh,sSoft;
    public static bool ValidParameter(string key,double value)=>key switch
    {
        "keySOn" or "keyInvert"=>value is 0 or 1,
        "keySLow" or "keySHigh" or "keySSoft"=>value is >=0 and <=1,
        _=>false
    };
    public LinearQualifierV1(IReadOnlyDictionary<string,double> p,Vector3 luma)
    {
        this.luma=luma;
        float V(string key,float fallback=0)=>(float)p.GetValueOrDefault(key,fallback);
        hueOn=V("keyHueOn")!=0;yOn=V("keyYOn")!=0;sOn=V("keySOn")!=0;invert=V("keyInvert")!=0;
        hue=V("keyHue");radius=V("keyRadius",30);soft=V("keySoft",10);
        low=V("keyLow");high=V("keyHigh",1);feather=V("keyFeather",.05f);
        sLow=V("keySLow");sHigh=V("keySHigh",1);sSoft=V("keySSoft",.05f);
    }
    private static float Smooth(float value){float t=Math.Clamp(value,0,1);return t*t*(3-2*t);}
    private static float Ramp(float outside,float width)=>outside<=0?1:width<=0?0:Smooth(1-outside/width);
    public float Weight(Vector3 rgb)
    {
        if(!float.IsFinite(rgb.X)||!float.IsFinite(rgb.Y)||!float.IsFinite(rgb.Z))throw new InvalidDataException("Nonfinite qualifier input");
        float max=MathF.Max(rgb.X,MathF.Max(rgb.Y,rgb.Z)),min=MathF.Min(rgb.X,MathF.Min(rgb.Y,rgb.Z)),span=max-min;
        float saturation=max>0?Math.Clamp(span/max,0,1):0;float weight=1;
        if(hueOn)
        {
            float h=span>1e-6f&&max>0?60*(max==rgb.X?(rgb.Y-rgb.Z)/span:max==rgb.Y?2+(rgb.Z-rgb.X)/span:4+(rgb.X-rgb.Y)/span):0;
            float distance=MathF.Abs((h-hue+540)%360-180);
            weight*=Smooth((saturation-.01f)/.04f)*Ramp(distance-radius,soft);
        }
        if(yOn){float y=Vector3.Dot(luma,rgb);weight*=Ramp(MathF.Max(low-y,y-high),feather);}
        if(sOn)weight*=Ramp(MathF.Max(sLow-saturation,saturation-sHigh),sSoft);
        return invert?1-weight:weight;
    }
}

public sealed partial class LinearGraphV8
{
    /// <summary>Selected node input weight, before its effect, opacity or bypass. Same compiled ranges and brush as rendering.</summary>
    public float SelectionWeight(Guid node,Vector3 document,double x,double y,Span<Vector3> scratch)
    {
        Finite(document);scratch[0]=enter?.Apply(document)??document;
        for(int i=0;i<ops.Length;i++)
        {
            var op=ops[i];var input=scratch[op.Input];
            if(op.Node.Id==node)return op.Selection(input,x,y);
            scratch[i+1]=op.Apply(input,op.Layer<0?default:scratch[op.Layer],x,y);
        }
        return 0;
    }
}
