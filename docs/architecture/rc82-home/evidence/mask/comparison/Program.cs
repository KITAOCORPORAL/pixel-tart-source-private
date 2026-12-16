using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using P=RAWSelectionAssistant.Core.Services.Projects;

if (args.Length != 1 || File.Exists(args[0])) throw new ArgumentException("Supply a new result path");
P.StudioLocalMask Complex()=>new(Enumerable.Range(0,20).Select(n=>new P.StudioMaskStroke(Enumerable.Range(0,1000).Select(i=>new P.StudioMaskPoint(.05+.9*i/999,.5+.35*Math.Sin(i*.01+n))).ToArray(),.025,.5,.5,1)).ToArray());
P.StudioLocalMask Sparse()=>new(Enumerable.Range(0,120).Select(n=>new P.StudioMaskStroke(Enumerable.Range(0,10).Select(i=>new P.StudioMaskPoint(.02+(n%12)*.08+i*.001,.03+(n/12)*.09+i*.0007)).ToArray(),.012,.5,.7,.9,n%7==0)).ToArray(),true);
string Hash(byte[] b)=>Convert.ToHexString(SHA256.HashData(b));
var rows=new List<object>();
foreach(var (name,mask,aspect,w,h,map) in new (string,P.StudioLocalMask,double,int,int,Func<double,double,(double,double,bool)>?)[]{
 ("RC8-complex-null",Complex(),1.5,512,342,null),
 ("UI-complex-identity",Complex(),1.5,512,342,(u,v)=>(u,v,true)),
 ("UI-complex-transform",Complex(),1.5,512,342,(u,v)=>{var p=new P.ProfessionalRawGeometry(.1,.15,.8,.7,1,true,2){StraightenDegrees=7}.SourceTuple(u,v,1.5);return(p.X,p.Y,true);}),
 ("UI-sparse-excluded",Sparse(),1.5,512,342,(u,v)=>(u,v,u>.12&&u<.91&&v>.08&&v<.87)),
 ("portrait-extreme",Sparse(),1e-8,96,128,(u,v)=>(u,v,true)),
 ("landscape-extreme",Sparse(),1e8,128,96,(u,v)=>(u,v,true)),
 ("normal-order-erase-invert",new P.StudioLocalMask([new([new(.2,.3),new(.8,.7)],.12,.8,.7,.5),new([new(.7,.3),new(.2,.7)],.1,0,.4,1,true),new([new(.5,.2),new(.5,.8)],.08,1,.6,.8)],true),1.5,128,96,(u,v)=>(u,v,true)),
 ("unusual-nonlinear-map",Sparse(),.67,96,128,(u,v)=>(.5+.45*Math.Sin(8*u),.5+.45*Math.Cos(5*v),u>.01)),
 ("radius-rounding-edge",new P.StudioLocalMask([new([new(.5,.5)],.125,0,1,1)]),1,64,64,(u,v)=>(u,v,true)),
 ("finite-extreme-scale",Sparse(),1e308,32,32,(u,v)=>(u,v,true))})
{
    var frozen=mask.Freeze();
    var clock=Stopwatch.StartNew();
    var pixels=P.StudioMaskRaster.Alpha(frozen,aspect,w,h,default,map);
    var elapsed=clock.Elapsed.TotalMilliseconds;
    var sampler=frozen.Compile(aspect);
    using var floatHash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    var reference=new byte[pixels.Length];
    for(int y=0;y<h;y++)for(int x=0;x<w;x++)
    {
        double u=(x+.5)/w,v=(y+.5)/h;
        var point=map?.Invoke(u,v)??(u,v,true);
        if(!point.Item3)continue;
        double alpha=sampler(point.Item1,point.Item2);
        floatHash.AppendData(BitConverter.GetBytes(alpha));
        int i=(y*w+x)*4;
        reference[i+2]=reference[i+3]=(byte)Math.Clamp(Math.Round(alpha*128),0,128);
    }
    if(!pixels.AsSpan().SequenceEqual(reference))throw new InvalidDataException(name);
    rows.Add(new {name,w,h,strokes=mask.Strokes.Count,points=mask.Strokes.Sum(s=>s.Points.Count),
        alphaSha=Hash(pixels),sampleSha=Convert.ToHexString(floatHash.GetHashAndReset()),elapsed});
}
var cm=Complex().Freeze();
Func<double,double,(double,double,bool)> identity=(u,v)=>(u,v,true);
var times=new List<double>();
for(int i=0;i<9;i++)
{
    var clock=Stopwatch.StartNew();
    var bytes=P.StudioMaskRaster.Alpha(cm,1.5,512,342,default,identity);
    times.Add(clock.Elapsed.TotalMilliseconds);
    if(Hash(bytes)!="27DBBF6D08C7FD066E13AFCA5D26EF62E02C03C4896696D5572797B5CE490200")
        throw new InvalidDataException("Changed mask");
}
var frames=new List<(int Value,double Ms)>();int active=0,maximum=0;
var timer=Stopwatch.StartNew();
var queue=new P.LatestPreviewQueue<int,double>(async(value,token)=>await Task.Run(()=>
{
    var n=Interlocked.Increment(ref active);maximum=Math.Max(maximum,n);
    try { return P.StudioMaskRaster.Alpha(cm,1.5,512,342,token,identity).Sum(x=>(double)x)+value; }
    finally { Interlocked.Decrement(ref active); }
},token),(rev,value,result)=>{lock(frames)frames.Add((value,timer.Elapsed.TotalMilliseconds));});
for(int i=0;i<100;i++){queue.Submit(i);await Task.Delay(20);}
int during;lock(frames)during=frames.Count;
await queue.Work;
if(maximum!=1||frames[^1].Value!=99)throw new InvalidDataException("Request order");
var core=typeof(P.StudioMaskRaster).Assembly;
var result=new {coreSha256=Hash(File.ReadAllBytes(core.Location)),rows,times,medianMs=times.Order().ElementAt(4),
    queue=new {firstMs=frames[0].Ms,during,total=frames.Count,last=frames[^1].Value,maximum},
    scope="Packaged Core on synthetic V1 input, actual mapped pixel centers and serial request queue. No WPF, screen, pen or export timing."};
File.WriteAllText(args[0],JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}));
Console.WriteLine($"{rows.Count} masks, median {result.medianMs:F2}ms, first in queue {frames[0].Ms:F2}ms, during {during}");
