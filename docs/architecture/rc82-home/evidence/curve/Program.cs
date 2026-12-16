using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using MathNet.Numerics.Interpolation;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using CurvePoint=RAWSelectionAssistant.Core.Services.Projects.ColorStudioToolProcessor.CurvePoint;

// External references are loaded only by this isolated numerical test, never by the application.
var root=Path.GetFullPath(args[1]);
if(Directory.Exists(root)) throw new IOException("New output required");
Directory.CreateDirectory(root);
string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
var math=Hash(typeof(CubicSpline).Assembly.Location);
if(math!="83B41A608E438409D6520D01124F52F57409E229791C0E074E315ACE7D9F4134") throw new IOException("Math.NET version");
var rawHash=Hash(args[0]);
if(rawHash!="5F1F9B5B7899D983042CA038E7718B4EF6BB9D0F54CE05C15B66BF86316C02DD")throw new IOException("Expected isolated approved A550 fixture");
var watch=Stopwatch.StartNew();
using var cms=new LcmsRgbEngine();
var d50=cms.StandardProfile(LinearGraphV8.Romm);
var definition=new ProfessionalRawDefinition {RawWideOutput=new(),ColorState=new(cms.StandardProfile("LibRawProPhotoD65LinearV1"),d50,cms.StandardProfile("sRGB"),Version:2)};
var master=await new ProfessionalRawDecoder().DecodeAsync(args[0],definition);
using var image=master.Image;
var decodeMs=watch.Elapsed.TotalMilliseconds;
var samples=new List<float> {-.21f,.18f,1.8f, .72f,.31f,.18f, 1.2f,.01f,.025f, .18f,.005f,1.3f, .001f,.002f,.003f, 0,0,0, 1,1,1, 4,4,4, 7,.5f,-.5f};
for(int i=0;i<65536;i+=13){var x=i/65535f;samples.AddRange([x,x,x]);}
var icc=new List<object>();
foreach(var space in new[]{"sRGB","DisplayP3","AdobeRGB","ProPhotoRGB"})
{
    var profile=cms.StandardProfile(space);
    using var t=cms.CreateTransform(profile,d50);
    var data=Enumerable.Range(0,3*1024).Select(k=>(ushort)(k*7919)/65535f).ToArray();
    samples.AddRange(t.Convert(data));icc.Add(new{space,profile.Sha256,count=data.Length/3});
}
for(int i=0;i<8192;i++) samples.AddRange(image.Rgb32.Span.Slice((int)((long)i*image.Width*image.Height/8192)*3,3).ToArray());
if(Hash(args[0])!=rawHash)throw new IOException("Input changed");
double[] xk=[0,.05,Math.Sqrt(.18/4),.38,.5,.75,1];
double[][] yk=[ [0,.063,.24,.397,.5,.69,.89],[0,.045,.206,.37,.49,.764,1],[0,.042,.209,.41,.534,.754,.99],[0,.057,.216,.375,.5,.74,.96],[0,.058,.235,.39,.45,.65,.82] ];
string[] names=["rgb","r","g","b","y"];
var parameters=new Dictionary<string,double>{{"pv8Curve",1}};
var cc=new List<Func<double,double>>();
var baseline=new List<Func<double,double>>();
for(int c=0;c<names.Length;c++)
{
    var y=yk[c];var key=names[c]+"_";parameters[key+"count"]=xk.Length;
    var points=xk.Select((xx,i)=>new CurvePoint(xx,y[i])).ToArray();
    for(int i=0;i<xk.Length;i++){parameters[key+"x"+i]=xk[i];parameters[key+"y"+i]=y[i];}
    var p=CubicSpline.InterpolatePchipSorted(xk,y);
    var slopes=xk.Select(p.Differentiate).ToArray();
    slopes[0]=(y[1]-y[0])/(xk[1]-xk[0]);slopes[^1]=(y[^1]-y[^2])/(xk[^1]-xk[^2]);
    cc.Add(CubicSpline.InterpolateHermiteSorted(xk,y,slopes).Interpolate);
    baseline.Add(t=>ColorStudioToolProcessor.EvaluateCurve(points,t));
}
var luma=new Vector3(.28807113f,.71184322f,.00008565f);
float[] Reference(List<Func<double,double>> curves)
{
    double Map(double v,int c)
    {
        double u=curves[c](Math.Sqrt(Math.Clamp(v,0,4)*.25));
        return 4*u*u+(v-Math.Clamp(v,0,4));
    }
    float[] rgb=samples.ToArray();
    for(int i=0;i<rgb.Length;i+=3)
    {
        for(int c=0;c<3;c++)rgb[i+c]=(float)Map(Map(rgb[i+c],0),c+1);
        var lum=Vector3.Dot(luma,new Vector3(rgb.AsSpan(i,3)));
        float offset=(float)Map(lum,4)-lum;
        for(int c=0;c<3;c++)rgb[i+c]+=offset;
    }
    return rgb;
}
void Save(string key,float[] v)=>File.WriteAllBytes(Path.Combine(root,key+".f32"),System.Runtime.InteropServices.MemoryMarshal.AsBytes(v.AsSpan()).ToArray());
Save("input",samples.ToArray());
watch.Restart();Save("math",Reference(cc));double mathMs=watch.Elapsed.TotalMilliseconds;
watch.Restart();Save("editor",Reference(baseline));double baselineMs=watch.Elapsed.TotalMilliseconds;
var runs=new List<object>();
if(args.Length==3 && args[2]=="product")
{
    var node=new ColorAdjustmentStackNode(Guid.NewGuid(),ColorStudioNodeType.Curve,"Curve",NumericParameters:parameters);
    foreach(var space in new[]{LinearGraphV8.Romm,LinearGraphV8.SRgb,LinearGraphV8.Ap1})
    {
        var graph=new LinearGraphV8(new([node],WorkingSpace:space,ProcessingVersion:8),1);
        var scratch=new Vector3[graph.Slots];var rgb=samples.ToArray();watch.Restart();
        for(int i=0;i<rgb.Length;i+=3)graph.Evaluate(new Vector3(rgb.AsSpan(i,3)),.5,.5,scratch).CopyTo(rgb,i);
        runs.Add(new{space,ms=watch.Elapsed.TotalMilliseconds}); Save(space,rgb);
    }
}
File.WriteAllText(Path.Combine(root,"run.json"),JsonSerializer.Serialize(new{rawHash,math,decodeMs,mathMs,baselineMs,icc,work=d50.Sha256,pixels=samples.Count/3,xk,yk,names,luma=new[]{luma.X,luma.Y,luma.Z},runs,peak=Process.GetCurrentProcess().PeakWorkingSet64}));
