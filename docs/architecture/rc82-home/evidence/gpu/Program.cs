using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text.Json;
using PixelTart.MatchV4.Dx12;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;

var root=Path.GetFullPath(args[1]);if(Directory.Exists(root))throw new IOException("Fresh output root required");Directory.CreateDirectory(root);
string Hash(ReadOnlySpan<float> v)=>Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(v)));
void Need(bool v,string m){if(!v)throw new InvalidDataException(m);}
ColorAdjustmentStackNode Tone(double ev,double contrast=0)=>new(Guid.NewGuid(),ColorStudioNodeType.BasicTone,"Tone",NumericParameters:new Dictionary<string,double>{{"exposure",ev},{"contrast",contrast}}){WideToolVersion=2,CompositeVersion=2};
ColorAdjustmentStack Stack(string space,StudioLayerBlend mode)
{
 var common=Tone(.25,30);var left=Tone(-.35,-20);var right=new ColorAdjustmentStackNode(Guid.NewGuid(),ColorStudioNodeType.WhiteBalance,"WB",NumericParameters:new Dictionary<string,double>{{"temperature",20},{"tint",10}}){WideToolVersion=2,CompositeVersion=2};
 var mix=new ColorAdjustmentStackNode(Guid.NewGuid(),ColorStudioNodeType.GraphMix,"Mix"){CompositeVersion=2,Blend=mode,Opacity=.37};var tail=Tone(.1,10);
 var stack=new ColorAdjustmentStack([common,left,right,mix,tail],WorkingSpace:space,ProcessingVersion:8);
 return stack with{Graph=StudioNodeGraph.FromSerial(stack.Nodes) with{Version=2,GroupAmount=.83,Edges=[new(StudioNodeGraph.Source,"rgb",common.Id,"rgb"),new(common.Id,"rgb",left.Id,"rgb"),new(common.Id,"rgb",right.Id,"rgb"),new(left.Id,"rgb",mix.Id,"base"),new(right.Id,"rgb",mix.Id,"layer"),new(mix.Id,"rgb",tail.Id,"rgb"),new(tail.Id,"rgb",StudioNodeGraph.Output,"rgb")]}};
}
float[] Cpu(LinearGraphV8 graph,float[] input)
{
 var output=new float[input.Length];Parallel.For(0,input.Length/3,new ParallelOptions{MaxDegreeOfParallelism=4},()=>new Vector3[graph.Slots],(i,_,scratch)=>{graph.Evaluate(new(input.AsSpan(i*3,3)),.5,.5,scratch).CopyTo(output.AsSpan(i*3,3));return scratch;},_=>{});return output;
}
object Error(float[] cpu,float[] gpu)
{
 double sum=0,max=0,relative=0;int worst=-1,nan=0;var diffs=new double[cpu.Length];
 for(int i=0;i<cpu.Length;i++){if(!float.IsFinite(gpu[i]))nan++;double e=Math.Abs((double)cpu[i]-gpu[i]);diffs[i]=e;sum+=e;if(e>max){max=e;worst=i;}relative=Math.Max(relative,e/Math.Max(1,Math.Abs(cpu[i])));}
 Array.Sort(diffs);Need(nan==0&&relative<=.00002,"GPU error gate");return new{maxAbs=max,meanAbs=sum/cpu.Length,p95=diffs[(int)(diffs.Length*.95)],maxScaled=relative,worstChannel=worst,nonfinite=nan};
}
var rawHash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[0])));
using var cms=new LcmsRgbEngine();var definition=new ProfessionalRawDefinition{RawWideOutput=new(),ColorState=new(cms.StandardProfile("LibRawProPhotoD65LinearV1"),cms.StandardProfile(LinearGraphV8.Romm),cms.StandardProfile("sRGB"),Version:2)};
var decoder=new ProfessionalRawDecoder();var master=await decoder.DecodeAsync(args[0],definition);using var image=master.Image;
var backend=new Dx12LinearGraphBackend();var rows=new List<object>();
foreach(var space in new[]{LinearGraphV8.Romm,LinearGraphV8.SRgb,LinearGraphV8.Ap1})foreach(var blend in new[]{StudioLayerBlend.Normal,StudioLayerBlend.Multiply,StudioLayerBlend.Screen,StudioLayerBlend.Darken,StudioLayerBlend.Lighten})
{
 var stack=Stack(space,blend);var graph=new LinearGraphV8(stack,1);Need(graph.ComputePlan is not null,"Admitted plan missing");
 var input=master.Image.Rgb32.Span.Slice(0,Math.Min(800*533*3,master.Image.Rgb32.Length)).ToArray();float[] edge=[-.2f,.18f,1.3f,0,0,0,1.4f,-.1f,2.2f,4,3,2];edge.CopyTo(input,0);
 var clock=Stopwatch.StartNew();var cpu=Cpu(graph,input);var cpuMs=clock.Elapsed.TotalMilliseconds;
 var gpu=backend.Execute(graph.ComputePlan!,input,default,out var timing);var error=Error(cpu,gpu);
 var restored=new LinearGraphV8(JsonSerializer.Deserialize<ColorAdjustmentStack>(JsonSerializer.Serialize(stack))!,1);var again=backend.Execute(restored.ComputePlan!,input,default,out _);Need(Hash(gpu)==Hash(again),"Reopen GPU differs");
 rows.Add(new{space,blend=blend.ToString(),inputHash=Hash(input),cpuHash=Hash(cpu),gpuHash=Hash(gpu),cpuMs,timing,error});
}
var runs=new List<object>();
foreach(int edge in new[]{320,800,1600})
{
 using var proxy=DocumentWorkingRendererV2.ProxyMaster(master,edge,default);var data=proxy.Rgb32.ToArray();var stack=Stack(LinearGraphV8.Ap1,StudioLayerBlend.Normal);var graph=new LinearGraphV8(stack,1);var recipe=definition with{LocalEdits=new(stack)};
 for(int repeat=0;repeat<4;repeat++)
 {
  var clock=Stopwatch.StartNew();var cpu=Cpu(graph,data);var cpuMs=clock.Elapsed.TotalMilliseconds;
  var gpu=backend.Execute(graph.ComputePlan!,data,default,out var timing);var error=Error(cpu,gpu);
  clock.Restart();using var cpuPreview=DocumentWorkingRendererV2.Preview(master with{Image=proxy},recipe,edge,default);var cpuPreviewMs=clock.Elapsed.TotalMilliseconds;
  clock.Restart();using(var owner=LinearGraphCompute.Register(backend)){using var auto=DocumentWorkingRendererV2.Preview(master with{Image=proxy},recipe,edge,default);var autoMs=clock.Elapsed.TotalMilliseconds;var displayError=Error(cpuPreview.Rgb32.ToArray(),auto.Rgb32.ToArray());runs.Add(new{edge,repeat,cpuMs,timing,error,cpuPreviewMs,autoPreviewMs=autoMs,displayError});}
 }
}
var low=new Dx12LinearGraphBackend(1<<20,2048);var lowGraph=new LinearGraphV8(Stack(LinearGraphV8.SRgb,StudioLayerBlend.Screen),1);var small=master.Image.Rgb32.Span[..(65536*3)].ToArray();var lowPixels=low.Execute(lowGraph.ComputePlan!,small,default,out var lowTiming);var lowError=Error(Cpu(lowGraph,small),lowPixels);
bool cancelled=false;try{backend.Execute(lowGraph.ComputePlan!,small,new(true),out _);}catch(OperationCanceledException){cancelled=true;}Need(cancelled,"Precancel missing");
using var cts=new CancellationTokenSource();cts.CancelAfter(2);var cancelClock=Stopwatch.StartNew();bool inFlight=false;try{backend.Execute(lowGraph.ComputePlan!,master.Image.Rgb32,cts.Token,out _);}catch(OperationCanceledException){inFlight=true;}Need(inFlight,"In-flight cancellation missing");
Need(rawHash==Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[0]))),"Source changed");
var result=new{status="PASS",rawHash,master.Image.Width,master.Image.Height,sourceDomain=master.Image.WorkingColorSpace,coreSha=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(LinearGraphV8).Assembly.Location))),backendSha=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(Dx12LinearGraphBackend).Assembly.Location))),rows,runs,lowBudget=new{lowTiming,lowError},preCancelled=cancelled,inFlightCancelled=inFlight,cancelMs=cancelClock.Elapsed.TotalMilliseconds,scope="Actual authorized RAW input; float CPU PV8 reference, negative/superwhite fixtures; compute + actual ICC preview timing, not Dispatcher/monitor; CPU export unchanged"};
await File.WriteAllTextAsync(Path.Combine(root,"result.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine("PV8_DX12_PASS");
