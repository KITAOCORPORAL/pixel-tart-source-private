using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text.Json;
using PixelTart.MatchV4.Dx12;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;

var root=args[1];if(Directory.Exists(root))throw new IOException("Fresh isolated output required");Directory.CreateDirectory(root);
string Hash(ReadOnlySpan<float> p)=>Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(p)));
void Need(bool c,string why){if(!c)throw new InvalidDataException(why);}
using var cms=new LcmsRgbEngine();var definition=new ProfessionalRawDefinition{RawWideOutput=new(),ColorState=new(cms.StandardProfile("LibRawProPhotoD65LinearV1"),cms.StandardProfile(LinearGraphV8.Romm),cms.StandardProfile("sRGB"),Version:2)};
var rawHash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[0])));var master=await new ProfessionalRawDecoder().DecodeAsync(args[0],definition);using var owner=master.Image;
var values=new List<float>();var sourcePixels=new List<int>();for(int i=0;i<master.Image.PixelCount;i+=223){values.AddRange(master.Image.Rgb32.Span.Slice(i*3,3).ToArray());sourcePixels.Add(i);}int rawCount=sourcePixels.Count;
var fixtures=new (string Label,Vector3 Rgb)[]{("neutral-black",new(0)),("neutral-near-zero",new(1e-8f)),("neutral-18pct",new(.18f)),("neutral-white",new(1)),("skin-like-numeric",new(.45f,.24f,.16f)),("red-clothing-like-numeric",new(.8f,.025f,.02f)),("blue-purple-like-numeric",new(.08f,.025f,.65f)),("black-fabric-like-numeric",new(.003f,.005f,.004f)),("white-shirt-like-numeric",new(.95f,1.05f,.98f)),("negative-numeric",new(-.2f,.18f,1.3f)),("superwhite-numeric",new(4,3,2)),("signed-near-zero",new(-1e-8f,0,1e-8f))};foreach(var f in fixtures){values.Add(f.Rgb.X);values.Add(f.Rgb.Y);values.Add(f.Rgb.Z);}var input=values.ToArray();string inputHash=Hash(input);
ColorAdjustmentStackNode Tone(double ev=0,double contrast=0)=>new(Guid.NewGuid(),ColorStudioNodeType.BasicTone,"tone",NumericParameters:new Dictionary<string,double>{{"exposure",ev},{"contrast",contrast}}){WideToolVersion=2,CompositeVersion=2};
ColorAdjustmentStack Plan(string space,string op)
{
 if(!op.StartsWith("mix-")){var n=op=="wb"?new ColorAdjustmentStackNode(Guid.NewGuid(),ColorStudioNodeType.WhiteBalance,"WB",NumericParameters:new Dictionary<string,double>{{"temperature",20},{"tint",10}}){WideToolVersion=2,CompositeVersion=2}:op=="exposure"?Tone(.75):op=="contrast"?Tone(0,40):Tone();return new([n],WorkingSpace:space,ProcessingVersion:8);}
 var branch=Tone(.5);var mix=new ColorAdjustmentStackNode(Guid.NewGuid(),ColorStudioNodeType.GraphMix,"mix"){CompositeVersion=2,Blend=Enum.Parse<StudioLayerBlend>(op[4..]),Opacity=.37};var nodes=new[]{branch,mix};return new(nodes,WorkingSpace:space,ProcessingVersion:8){Graph=StudioNodeGraph.FromSerial(nodes) with{Version=2,Edges=[new(StudioNodeGraph.Source,"rgb",branch.Id,"rgb"),new(StudioNodeGraph.Source,"rgb",mix.Id,"base"),new(branch.Id,"rgb",mix.Id,"layer"),new(mix.Id,"rgb",StudioNodeGraph.Output,"rgb")]}};
}
float[] Cpu(LinearGraphV8 graph){var result=new float[input.Length];var scratch=new Vector3[graph.Slots];for(int i=0;i<input.Length/3;i++)graph.Evaluate(new(input.AsSpan(i*3,3)),.5,.5,scratch).CopyTo(result.AsSpan(i*3,3));return result;}
object Metrics(float[] cpu,float[] gpu,int start,int pixels)
{
 const double epsilon=1e-6;double max=0,sum=0,scaled=0,relative=0,relativeSum=0,nearMax=0;int worst=start*3,relativeWorst=start*3,nearCount=0,relativeCount=0,nan=0;var nonfinite=new List<int>();
 for(int i=start*3;i<(start+pixels)*3;i++)
 {
  if(!float.IsFinite(cpu[i])||!float.IsFinite(gpu[i])){nan++;if(nonfinite.Count<16)nonfinite.Add(i);continue;}
  double e=Math.Abs((double)cpu[i]-gpu[i]);sum+=e;if(e>max){max=e;worst=i;}scaled=Math.Max(scaled,e/Math.Max(1,Math.Abs(cpu[i])));
  if(Math.Abs(cpu[i])>=epsilon){double r=e/Math.Abs(cpu[i]);relativeSum+=r;relativeCount++;if(r>relative){relative=r;relativeWorst=i;}}
  else{nearCount++;nearMax=Math.Max(nearMax,e);}
 }
 object Location(int at){int pixel=at/3;return pixel<rawCount?new{kind="authorized-RAW-sample",sample=pixel,sourceX=sourcePixels[pixel]%master.Image.Width,sourceY=sourcePixels[pixel]/master.Image.Width,channel="RGB"[at%3].ToString()}:new{kind="explicit-numeric-point:"+fixtures[pixel-rawCount].Label,sample=pixel,sourceX=-1,sourceY=-1,channel="RGB"[at%3].ToString()};}
 Need(nan==0&&scaled<=2e-5,"Published GPU finite/scaled gate");return new{pixels,channels=pixels*3,maxAbs=max,meanAbs=sum/(pixels*3),maxScaled=scaled,maxRelativeAboveEpsilon=relative,meanRelativeAboveEpsilon=relativeCount>0?relativeSum/relativeCount:0,relativeEpsilon=epsilon,relativeCount,nearZeroCount=nearCount,nearZeroMaxAbs=nearMax,nearZeroPolicy="Relative error omitted for abs(CPU)<1e-6; absolute error retained, scaled gate abs(error)/max(1,abs(CPU))",worst=Location(worst),worstCpu=cpu[worst],worstGpu=gpu[worst],worstRelative=Location(relativeWorst),nonfinite=nan,nonfiniteChannelPositions=nonfinite};
}
var backend=new Dx12LinearGraphBackend();var rows=new List<object>();
foreach(string space in new[]{LinearGraphV8.Romm,LinearGraphV8.SRgb,LinearGraphV8.Ap1})foreach(string op in new[]{"identity-roundtrip","exposure","contrast","wb","mix-Normal","mix-Multiply","mix-Screen","mix-Darken","mix-Lighten"})
{
 var stack=Plan(space,op);var graph=new LinearGraphV8(stack,1);Need(graph.ComputePlan is not null,"GPU subset not admitted");var times=new List<object>();float[]? cpu=null,gpu=null;
 for(int repeat=0;repeat<3;repeat++)
 {
  var clock=Stopwatch.StartNew();cpu=Cpu(graph);double cpuMs=clock.Elapsed.TotalMilliseconds;gpu=backend.Execute(graph.ComputePlan!,input,default,out var timing);
  Need(timing.Backend=="DX12-PV8"&&timing.Tiles>0,"GPU path was not reached");Need(Hash(input)==inputHash,"Input mutated");times.Add(new{repeat,cold=repeat==0,cpuMs,timing});
 }
 rows.Add(new{space,op,operations=graph.ComputePlan!.Operations,slots=graph.ComputePlan.Slots,raw=Metrics(cpu!,gpu!,0,rawCount),numeric=Metrics(cpu!,gpu!,rawCount,fixtures.Length),cpuHash=Hash(cpu!),gpuHash=Hash(gpu!),times,matrixScope=space==LinearGraphV8.Romm?"D50 document/working identical; no enter/leave matrices":"Product path includes D50-to-working and working-to-D50 matrices. Identity preserves original when output equals input slot; cannot claim isolated matrix kernel.",operatorScope=op.StartsWith("mix-")?"Minimum reachable distinct layer: +0.5EV branch then mixer opacity0.37; cannot remove exposure/enter/leave costs":"One product operation, with space enter/leave as declared"});Console.WriteLine(space+" "+op+" PASS");
}
Need(rawHash==Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[0]))),"RAW changed");
File.WriteAllText(Path.Combine(root,"result.json"),JsonSerializer.Serialize(new{status="PASS",rawHash,master.Image.Width,master.Image.Height,rawSampleStride=223,rawSampleCount=rawCount,numericPointCount=fixtures.Length,inputHash,numericPoints=fixtures.Select(f=>new{f.Label,r=f.Rgb.X,g=f.Rgb.Y,b=f.Rgb.Z,scope="Uncalibrated linear D50 numeric stimulus, not measured skin/fabric or RAW sensor value"}),coreSha=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(LinearGraphV8).Assembly.Location))),backendSha=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(Dx12LinearGraphBackend).Assembly.Location))),rows,scope="Third packaged CPU float and real DX12 backend; minimum reachable operator paths, three domains, host upload/dispatch/readback not GPU timestamps or UI draw; no new dependencies"},new JsonSerializerOptions{WriteIndented=true}));
