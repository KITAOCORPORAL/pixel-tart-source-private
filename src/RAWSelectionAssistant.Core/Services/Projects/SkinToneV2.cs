using RAWSelectionAssistant.Core.Services.Color;
namespace RAWSelectionAssistant.Core.Services.Projects;

/// <summary>Explicit display-sRGB V2: uniform low-frequency lightness, retain source texture.
/// Independent local-regression implementation; never used for extended-linear PV8 input.</summary>
public static class SkinToneV2
{
    public static bool RequiresFullFrame(ColorAdjustmentStackNode node) => node.Type == ColorStudioNodeType.SkinTone && Enabled(node);
    public static bool Enabled(ColorAdjustmentStackNode node) => node.NumericParameters.GetValueOrDefault("skin_version") == 2;
    public static void Validate(ColorAdjustmentStackNode node)
    {
        if (node.NumericParameters.TryGetValue("skin_version", out var version) && version is not (1 or 2))
            throw new ArgumentException("不支持的肤色算法版本；原配方保持。 ");
    }
    public static HighBitDepthImageBuffer Apply(HighBitDepthImageBuffer source, ColorAdjustmentStackNode node, CancellationToken token)
    {
        Validate(node);
        double P(string key) => ColorStudioToolCatalog.Value(node, key);
        var width=source.Width;var height=source.Height;var count=checked(width*height);
        // L, low a/b, base, regression coefficient, one reusable separable scratch plane.
        // Reserve native-equivalent work too, rather than hide these arrays behind forced GC.
        using var budget=StudioGlobalResources.ReserveWork(checked((long)count*6*sizeof(float)));
        var light=new float[count];var lowA=new float[count];var lowB=new float[count];
        var mean=new float[count];var coeff=new float[count];var scratch=new float[count];
        var input=source.Rgb32.Span;
        for(int i=0;i<count;i++)
        {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            var lab=OklabColorSpace.FromSrgb(input[3*i],input[3*i+1],input[3*i+2]);
            light[i]=(float)lab.L;lowA[i]=(float)lab.A;lowB[i]=(float)lab.B;coeff[i]=(float)(lab.L*lab.L);
        }
        var radius=Math.Max(1,(int)Math.Round(50d*Math.Max(width,height)/1600));
        var smoothRadius=Math.Max(1,(int)Math.Round(25d*Math.Max(width,height)/1600));
        Mean(light,mean,scratch,width,height,radius,token);
        Mean(coeff,coeff,scratch,width,height,radius,token);
        for(int i=0;i<count;i++)
        {
            var variance=Math.Max(0,coeff[i]-(double)mean[i]*mean[i]);
            var a=variance/(variance+.01);coeff[i]=(float)a;mean[i]=(float)(mean[i]*(1-a));
        }
        Mean(coeff,coeff,scratch,width,height,radius,token);
        Mean(mean,mean,scratch,width,height,radius,token);
        for(int i=0;i<count;i++)mean[i]=coeff[i]*light[i]+mean[i];
        Mean(lowA,lowA,scratch,width,height,smoothRadius,token);
        Mean(lowA,lowA,scratch,width,height,smoothRadius,token);
        Mean(lowB,lowB,scratch,width,height,smoothRadius,token);
        Mean(lowB,lowB,scratch,width,height,smoothRadius,token);
        for(int i=0;i<count;i++)
        {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            var hue=Math.Atan2(lowB[i],lowA[i])*180/Math.PI;
            var chroma=Math.Sqrt((double)lowA[i]*lowA[i]+(double)lowB[i]*lowB[i]);
            var weight=Weight(hue,chroma,mean[i],P("center_hue"),P("hue_width"),P("feather"));
            lowB[i]=(float)weight;mean[i]=(float)(weight*(P("target_lightness")-mean[i]));
        }
        Mean(mean,mean,scratch,width,height,smoothRadius,token);
        Mean(mean,mean,scratch,width,height,smoothRadius,token);
        var output=GraphPixelAllocation.Allocate(input.Length);
        var hu=P("hue_uniformity")/100;var cu=P("chroma_uniformity")/100;var lu=P("lightness_uniformity")/100;
        for(int i=0;i<count;i++)
        {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            var lab=OklabColorSpace.FromSrgb(input[3*i],input[3*i+1],input[3*i+2]);
            var hue=Math.Atan2(lab.B,lab.A)*180/Math.PI;
            var weight=Weight(hue,lab.Chroma,lab.L,P("center_hue"),P("hue_width"),P("feather"));
            if((lowB[i]==0||lu==0)&&(weight==0||(hu==0&&cu==0)))
            {input.Slice(3*i,3).CopyTo(output.AsSpan(3*i,3));continue;}
            var h=hue+Wrap(P("target_hue")-hue)*hu*weight;
            var c=lab.Chroma+(P("target_chroma")-lab.Chroma)*cu*weight;
            var l=lab.L+(lowB[i]>0?lu*mean[i]:0);
            var rgb=OklabColorSpace.ToSrgbGamutMappedFloat(new(l,Math.Cos(h*Math.PI/180)*c,Math.Sin(h*Math.PI/180)*c));
            output[3*i]=(float)rgb.R;output[3*i+1]=(float)rgb.G;output[3*i+2]=(float)rgb.B;
        }
        token.ThrowIfCancellationRequested();
        return new(source.Width,source.Height,output,source.SourceBitDepth,source.WorkingColorSpace,source.Orientation,source.Metadata);
    }
    private static double Weight(double hue,double chroma,double light,double center,double width,double feather) =>
        (1-Smooth(width,width+feather,Math.Abs(Wrap(hue-center))))*Smooth(.015,.05,chroma)*Smooth(.08,.3,light)*(1-Smooth(.9,1,light));
    private static double Wrap(double value) => (value+540)%360-180;
    private static double Smooth(double lo,double hi,double value){var t=Math.Clamp((value-lo)/(hi-lo),0,1);return t*t*(3-2*t);}
    // Two separable sliding sums. Truncated windows are normalized by their actual sample count.
    // The full horizontal pass completes before vertical output, so source==destination is valid.
    private static void Mean(float[] source,float[] dest,float[] scratch,int width,int height,int radius,CancellationToken token)
    {
        radius=Math.Min(radius,Math.Max(width,height));
        for(int y=0;y<height;y++)
        {
            token.ThrowIfCancellationRequested();double sum=0;int left=0,right=-1;
            for(int x=0;x<width;x++)
            {
                var end=Math.Min(width-1,x+radius);while(right<end)sum+=source[y*width+(++right)];
                var begin=Math.Max(0,x-radius);while(left<begin)sum-=source[y*width+(left++)];
                scratch[y*width+x]=(float)(sum/(right-left+1));
            }
        }
        for(int x=0;x<width;x++)
        {
            if((x&15)==0)token.ThrowIfCancellationRequested();double sum=0;int top=0,bottom=-1;
            for(int y=0;y<height;y++)
            {
                var end=Math.Min(height-1,y+radius);while(bottom<end)sum+=scratch[(++bottom)*width+x];
                var begin=Math.Max(0,y-radius);while(top<begin)sum-=scratch[(top++)*width+x];
                dest[y*width+x]=(float)(sum/(bottom-top+1));
            }
        }
    }
}