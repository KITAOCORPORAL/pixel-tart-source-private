using System.Numerics;
using RAWSelectionAssistant.Core.Services.Color;

namespace RAWSelectionAssistant.Core.Services.Projects;

/// <summary>V8 is an edit version, independent of the PV4/PV5 source decoder and graph topology version.
/// Both ports of every operation carry extended linear RGB in the same explicitly selected space.</summary>
public sealed partial class LinearGraphV8
{
    public const int Version = 8;
    public const string SRgb = "LinearSRgbD65", Romm = DocumentWorkingRendererV2.Space, Ap1 = "ACEScgAP1D60";
    public static bool IsSpace(string space) => space is SRgb or Romm or Ap1;
    public static bool IsActive(ProfessionalRawDefinition d) => d.LocalEdits?.Stack.ProcessingVersion == Version;
    public static bool Compatible(ColorAdjustmentStack a, ColorAdjustmentStack b) =>
        a.ProcessingVersion != Version && b.ProcessingVersion != Version ||
        a.ProcessingVersion == b.ProcessingVersion && a.WorkingSpace == b.WorkingSpace;

    public static bool Supported(ColorAdjustmentStackNode n)
    {
        if (n.Type is not (ColorStudioNodeType.BasicTone or ColorStudioNodeType.WhiteBalance or ColorStudioNodeType.GraphMix or ColorStudioNodeType.Curve)
            || n.Blend is not (StudioLayerBlend.Normal or StudioLayerBlend.Multiply or StudioLayerBlend.Screen or StudioLayerBlend.Darken or StudioLayerBlend.Lighten)
            || n.FilmSettings is not null || n.Samples.Count != 0 || n.NegativeSamples.Count != 0) return false;
        if (n.Type==ColorStudioNodeType.Curve && !LinearCurveV1.Valid(n)) return false;
        foreach (var (key,value) in n.NumericParameters)
        {
            if (!double.IsFinite(value)) return false;
            if (n.Type==ColorStudioNodeType.Curve && !key.StartsWith("key",StringComparison.Ordinal)) continue;
            if (key == "exposure" && n.Type == ColorStudioNodeType.BasicTone && Math.Abs(value) <= 10) continue;
            if (n.Type == ColorStudioNodeType.WhiteBalance && key is "temperature" or "tint" && Math.Abs(value) <= 100) continue;
            if (n.Type == ColorStudioNodeType.BasicTone && key is "contrast" or "highlights" or "shadows" or "whites" or "blacks" or "saturation" && Math.Abs(value) <= 100) continue;
            if (key is "keyHueOn" or "keyYOn" && value is 0 or 1) continue;
            if (key=="keyVersion" && value==1)continue;
            if (n.NumericParameters.GetValueOrDefault("keyVersion")==1 && LinearQualifierV1.ValidParameter(key,value))continue;
            if (key == "keyHue" && value is >=0 and <=360 || key is "keyRadius" or "keySoft" && value is >=0 and <=180) continue;
            if (key is "keyLow" or "keyHigh" or "keyFeather" && value is >=0 and <=4) continue;
            return false;
        }
        return n.NumericParameters.GetValueOrDefault("keyLow") <= n.NumericParameters.GetValueOrDefault("keyHigh",1) &&
            n.NumericParameters.GetValueOrDefault("keySLow")<=n.NumericParameters.GetValueOrDefault("keySHigh",1);
    }

    private readonly record struct Matrix(Vector3 R, Vector3 G, Vector3 B)
    {
        public Matrix(ColorMatrix3x3 a) : this(new((float)a.M11,(float)a.M12,(float)a.M13),
            new((float)a.M21,(float)a.M22,(float)a.M23), new((float)a.M31,(float)a.M32,(float)a.M33)) { }
        public Vector3 Apply(Vector3 v) => new(Vector3.Dot(R,v), Vector3.Dot(G,v), Vector3.Dot(B,v));
    }

    // Solve the primaries at their declared white in double. Do not mix rounded legacy tables with xy whites.
    private static ColorMatrix3x3 Inverse(ColorMatrix3x3 m)
    {
        var (a,b,c,d,e,f,g,h,i) = m;
        var det = a*(e*i-f*h) - b*(d*i-f*g) + c*(d*h-e*g);
        return new((e*i-f*h)/det,(c*h-b*i)/det,(b*f-c*e)/det,(f*g-d*i)/det,(a*i-c*g)/det,
            (c*d-a*f)/det,(d*h-e*g)/det,(b*g-a*h)/det,(a*e-b*d)/det);
    }
    private sealed record Space(double X, double Y, ColorMatrix3x3 Xyz)
    {
        public static Space Create(double x,double y,double rx,double ry,double gx,double gy,double bx,double by)
        {
            var m = new ColorMatrix3x3(rx,gx,bx,ry,gy,by,1-rx-ry,1-gx-gy,1-bx-by);
            var scale = Inverse(m).Transform(new(x/y,1,(1-x-y)/y));
            return new(x,y,m.Multiply(ColorMatrix3x3.Diagonal(scale)));
        }
        public Matrix From(double x, double y, ColorMatrix3x3 source) =>
            new(Inverse(Xyz).Multiply(LinearRgbColorScience.ChromaticAdaptation(x,y,X,Y)).Multiply(source));
    }
    private static readonly Space D50 = Space.Create(.3457,.3585,.7347,.2653,.1596,.8404,.0366,.0001);
    private static readonly Space D65 = Space.Create(.3127,.329,.64,.33,.30,.60,.15,.06);
    private static readonly Space D60 = Space.Create(.32168,.33767,.713,.293,.165,.830,.128,.044);

    private sealed class Operation
    {
        public readonly int Input, Layer;
        public readonly ColorAdjustmentStackNode Node;
        private readonly Func<double,double,double>? mask;
        public readonly Matrix? white;
        public readonly Vector3 luma;
        public readonly float strength, exposure, contrast, highlights, shadows, whites, blacks, saturation;
        private readonly float angle, radius, soft, low, high, feather;
        private readonly bool keyHue, keyY, tone;
        private readonly LinearQualifierV1? qualifier;
        private readonly LinearCurveV1? curve;
        public Operation(ColorAdjustmentStackNode node, Space space, int input, int layer, double aspect, CancellationToken token)
        {
            Input=input; Layer=layer; Node=node;
            if (node.Type==ColorStudioNodeType.Curve) curve=new LinearCurveV1(node);
            mask=node.LocalMask?.Compile(aspect,token);
            float P(string key, double fallback=0) => (float)node.NumericParameters.GetValueOrDefault(key,fallback);
            var xyz=space.Xyz;
            luma=new((float)xyz.M21,(float)xyz.M22,(float)xyz.M23);
            strength=node.Enabled?(float)node.Opacity:0;
            if (node.Type==ColorStudioNodeType.WhiteBalance && (P("temperature")!=0 || P("tint")!=0))
                white=space.From(space.X-.00025*P("temperature"),space.Y+.0002*P("tint"),xyz);
            exposure=MathF.Pow(2,P("exposure")); contrast=P("contrast")*.0025f;
            highlights=P("highlights")*.008f; shadows=P("shadows")*.008f;
            whites=P("whites")*.004f; blacks=P("blacks")*.004f; saturation=P("saturation")*.01f;
            tone=contrast!=0 || highlights!=0 || shadows!=0 || whites!=0 || blacks!=0;
            keyHue=P("keyHueOn")!=0; angle=P("keyHue"); radius=P("keyRadius",30); soft=P("keySoft",10);
            keyY=P("keyYOn")!=0; low=P("keyLow"); high=P("keyHigh",1); feather=P("keyFeather",.05);
            if(P("keyVersion")==1)qualifier=new(node.NumericParameters,luma);
        }
        private static float Ramp(float outside, float width) => outside<=0?1:width<=0?0:MathF.Max(0,1-outside/width);
        private float HueWeight(Vector3 v)
        {
            var top=MathF.Max(v.X,MathF.Max(v.Y,v.Z));
            var span=top-MathF.Min(v.X,MathF.Min(v.Y,v.Z));
            if (top<=0 || span<=1e-6f) return 0;
            float hue=60*(top==v.X?(v.Y-v.Z)/span:top==v.Y?2+(v.Z-v.X)/span:4+(v.X-v.Y)/span);
            float distance=MathF.Abs((hue-angle+540)%360-180);
            return Math.Clamp((span/top-.01f)/.04f,0,1)*Ramp(distance-radius,soft);
        }
        public float Selection(Vector3 input,double x,double y)
        {
            float w=qualifier?.Weight(input)??((keyHue?HueWeight(input):1)*(keyY?Ramp(MathF.Max(low-Vector3.Dot(luma,input),Vector3.Dot(luma,input)-high),feather):1));
            return w*(float)(mask?.Invoke(x,y)??1);
        }
        public Vector3 Apply(Vector3 input,Vector3 layer,double x,double y)
        {
            if (strength==0) return input;
            float amount=strength, lum=Vector3.Dot(luma,input);
            if(qualifier is not null)amount*=qualifier.Weight(input);
            else
            {
                if (keyHue) amount*=HueWeight(input);
                if (keyY) amount*=Ramp(MathF.Max(low-lum,lum-high),feather);
            }
            if (mask!=null) amount*=(float)mask(x,y);
            if (amount==0) return input;
            Vector3 effect;
            if (Layer>=0) effect=layer;
            else if (curve is not null) effect=curve.Apply(input,luma);
            else if (white is {} wb) effect=wb.Apply(input);
            else
            {
                float gain=exposure;
                if (tone && lum>0)
                {
                    float t=lum*lum, ev=0;
                    if (contrast!=0) { float s=MathF.Log2(lum/.18f); ev=contrast*s/MathF.Sqrt(1+s*s); }
                    ev+=shadows*(.0324f/(t+.0324f))+highlights*(t/(t+.5625f))+blacks*(.0016f/(t+.0016f))+whites*(t/(t+1));
                    gain*=MathF.Pow(2,ev);
                }
                effect=(input+saturation*(input-new Vector3(lum)))*gain;
            }
            var mixed=Node.Blend switch
            {
                StudioLayerBlend.Normal => effect,
                StudioLayerBlend.Multiply => input*effect,
                StudioLayerBlend.Screen => Vector3.One-(Vector3.One-input)*(Vector3.One-effect),
                StudioLayerBlend.Darken => Vector3.Min(input,effect),
                StudioLayerBlend.Lighten => Vector3.Max(input,effect),
                _ => throw new InvalidDataException("未定义线性混合方式。")
            };
            return Finite(amount==1?mixed:input+(mixed-input)*amount);
        }
    }
    private static Vector3 Finite(Vector3 v) => float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z)
        ? v : throw new InvalidDataException("线性节点出现非有限 RGB，未输出此图像。");
    private readonly Matrix? enter, leave;
    private readonly float group;
    private readonly Operation[] ops;
    private readonly string domain;
    public LinearGraphV8(ColorAdjustmentStack stack, double aspect, CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        stack=stack.Normalize();
        if (stack.ProcessingVersion!=Version || !double.IsFinite(aspect) || aspect<=0) throw new InvalidDataException("PV8 输入域无效。");
        domain=stack.WorkingSpace;
        var space=domain switch { SRgb=>D65, Romm=>D50, Ap1=>D60, _=>throw new NotSupportedException(domain) };
        if (space!=D50) { enter=space.From(D50.X,D50.Y,D50.Xyz); leave=D50.From(space.X,space.Y,space.Xyz); }
        var graph=stack.Graph??StudioNodeGraph.FromSerial(stack.Nodes);
        group=graph.GroupEnabled?(float)graph.GroupAmount:0;
        var route=graph.RoutedIds(stack.Nodes);
        var byId=stack.Nodes.ToDictionary(n=>n.Id);
        var index=new Dictionary<Guid,int>{{StudioNodeGraph.Source,0}};
        ops=new Operation[group==0?0:route.Count];
        for (int i=0;i<ops.Length;i++)
        {
            var id=route[i]; var node=byId[id];
            int Port(string name) => index[graph.Edges.Single(e=>e.To==id&&e.Input==name).From];
            bool mix=node.Type==ColorStudioNodeType.GraphMix;
            ops[i]=new(node,space,Port(mix?"base":"rgb"),mix?Port("layer"):-1,aspect,token);
            index.Add(id,i+1);
        }
        PreviewComputePlan=BuildComputePlan();
    }
    // One scratch array per worker. Shared ancestors occupy one slot, not one full frame per branch.
    public int Slots => ops.Length+1;
    public Vector3 Evaluate(Vector3 document,double x,double y,Span<Vector3> scratch,Proxy? proxy=null,int pixel=0)
    {
        Finite(document);
        if (ops.Length==0) return document;
        scratch[0]=enter?.Apply(document)??document;
        for (int i=0;i<ops.Length;i++)
        {
            var op=ops[i];
            if (proxy?.Cached[i] is {} hit) scratch[i+1]=new(hit.Buffer.Rgb32.Span.Slice(pixel*3,3));
            else
            {
                var v=op.Apply(scratch[op.Input],op.Layer<0?default:scratch[op.Layer],x,y);
                scratch[i+1]=v;
                if (proxy?.Staging[i] is {} slot) v.CopyTo(slot.AsSpan(pixel*3,3));
            }
        }
        var output=scratch[ops.Length];
        if (output==scratch[0]) return document;
        if (group!=1) output=scratch[0]+(output-scratch[0])*group;
        return Finite(leave?.Apply(output)??output);
    }
    // Only whole 800-edge area proxies can enter this cache. No full-size image or incomplete band is published.
    public sealed class Proxy : IDisposable
    {
        internal readonly LeasedPreviewBufferCache.Lease?[] Cached;
        internal readonly float[]?[] Staging;
        private readonly string[] keys;
        private readonly List<IDisposable> reservations=[];
        private readonly GraphInteractiveCache cache;
        private readonly int width,height;
        private readonly long generation;
        private readonly string domain;
        internal Proxy(LinearGraphV8 graph, GraphInteractiveCache cache,string context,int width,int height)
        {
            this.cache=cache; generation=cache.Generation; domain=graph.domain;
            this.width=width; this.height=height;
            int count=graph.ops.Length;
            Cached=new LeasedPreviewBufferCache.Lease?[count]; Staging=new float[count][];
            keys=new string[count+1]; keys[0]=context;
            try
            {
                for (int i=0;i<count-1;i++)
                {
                    var op=graph.ops[i];
                    keys[i+1]=GraphInteractiveCache.Key(context,op.Node,op.Layer<0?["rgb:"+keys[op.Input]]:
                        ["base:"+keys[op.Input],"layer:"+keys[op.Layer]]);
                    if (i<count-9) continue;
                    Cached[i]=cache.Acquire(keys[i+1]);
                    if (Cached[i]!=null) continue;
                    reservations.Add(StudioGlobalResources.ReserveWork(checked((long)width*height*12)));
                    Staging[i]=new float[width*height*3];
                }
            }
            catch { Dispose(); throw; }
        }
        internal void Publish(CancellationToken token)
        {
            for (int i=0;i<Staging.Length;i++) if (Staging[i] is {} data)
            {
                token.ThrowIfCancellationRequested();
                using var buffer=new HighBitDepthImageBuffer(width,height,data,"32f",domain);
                cache.Store(keys[i+1],buffer,generation);
            }
        }
        public void Dispose()
        {
            foreach(var lease in Cached) lease?.Dispose();
            foreach(var hold in reservations) hold.Dispose();
            reservations.Clear();
        }
    }
    internal Proxy? BeginProxy(ProfessionalRawMaster m, ProfessionalRawDefinition d, GraphInteractiveCache? cache,int width,int height)
    {
        if(cache is null || Math.Max(width,height)>800 || Math.Max(m.Image.Width,m.Image.Height)>800 ||
            ops.Length<2 || string.IsNullOrEmpty(m.Contract.SourceSha256)) return null;
        var context=System.Text.Json.JsonSerializer.Serialize(new{version=Version,domain,m.Contract.SourceSha256,m.Contract.DecodeKey,
            m.Image.Width,m.Image.Height,m.Image.Orientation,m.Image.WorkingColorSpace,d.Geometry,outputWidth=width,outputHeight=height,sampling="Area800V1"});
        return new(this,cache,context,width,height);
    }
}
