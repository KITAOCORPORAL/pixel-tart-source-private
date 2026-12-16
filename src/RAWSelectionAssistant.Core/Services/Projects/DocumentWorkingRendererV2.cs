using System.Numerics;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;
namespace RAWSelectionAssistant.Core.Services.Projects;
/// <summary>Minimum admitted scene-independent linear RGB path: D50 ROMM primaries, gamma1, float32. No legacy SDR tools.</summary>
public static class DocumentWorkingRendererV2
{
 public const string Space="LinearProPhotoD50V2";
 public sealed record Prepared(ProfessionalRawDefinition Definition,(ColorAdjustmentStackNode Node,Func<double,double,double>? Mask,LinearWideToolsV1.Prepared Tool)[] Nodes, LinearGraphV8? Graph=null);
 public static Prepared Prepare(ProfessionalRawMaster m,ProfessionalRawDefinition d,CancellationToken token){ProfessionalRawPipeline.ValidateMaster(m,d);Validate(d);var size=ProfessionalRawPipeline.OrientedSize(m);
  if(LinearGraphV8.IsActive(d))
  {
   var frozen=d with{LocalEdits=d.LocalEdits!.Freeze()};
   return new(frozen,[],new LinearGraphV8(frozen.LocalEdits.Stack,(double)size.Width/size.Height,token));
  }
  return new(d with{LocalEdits=d.LocalEdits?.Freeze()},((d.LocalEdits is{} local?StudioGraphRouting.Nodes(local.Stack).Where(n=>n.Enabled):[])).Select(n=>(n,n.LocalMask?.Compile((double)size.Width/size.Height,token),new LinearWideToolsV1.Prepared(n))).ToArray());}
 public static void Validate(ProfessionalRawDefinition d)
 {
  if(LinearGraphV8.IsActive(d))
  {
   if(d.ColorState?.Version!=2 || d.ExposureEv!=0 || d.SceneExposure!=null || d.SrgbExposure!=null || d.InstantFilm!=null || d.InstantInput!=null)
    throw new InvalidDataException("PV8 需要线性 D50 文档，基础曝光为零且无叠加显影。");
   d.LocalEdits!.Stack.Normalize();
   return;
  }
  if(d.ColorState?.Version!=2)return;
  if(d.LocalEdits?.Stack.Graph?.Version==2)throw new NotSupportedException("线性宽域并行合流尚未准入；保留定义，未转sRGB或压平。");
  foreach(var n in d.LocalEdits?.Stack.Nodes??[])
   if(!LinearWideToolsV1.Supported(n)||Math.Abs(n.NumericParameters.GetValueOrDefault("exposure"))>10)
    throw new NotSupportedException("线性工作域支持曝光、相对白平衡、对比度/高光/阴影；其他工具尚未适配。");
 }
 public static HighBitDepthImageBuffer Region(ProfessionalRawMaster m,ProfessionalRawDefinition d,int left,int top,int w,int h,CancellationToken token,Prepared? prepared=null,LinearGraphV8.Proxy? proxy=null)
 {
  prepared??=Prepare(m,d,token);
  var size=ProfessionalRawLocalRenderer.Size(m,prepared.Definition);
  if(left<0||top<0||w<=0||h<=0||w>size.Width-left||h>size.Height-top)throw new ArgumentOutOfRangeException();
  var data=new float[checked(w*h*3)];
  FillRegion(m,prepared,left,top,w,h,data,token,proxy);
  return new(w,h,data,"32f",Space,1);
 }
 private static void FillRegion(ProfessionalRawMaster m,Prepared prepared,int left,int top,int w,int h,
   Span<float> data,CancellationToken token,LinearGraphV8.Proxy? proxy,bool applyGraph=true)
 {
  var d=prepared.Definition;var size=ProfessionalRawLocalRenderer.Size(m,d);
  var oriented=ProfessionalRawPipeline.OrientedSize(m);var g=d.Geometry??new();
  Span<Vector3> scratch=stackalloc Vector3[prepared.Graph?.Slots??0];
  var nodes=prepared.Nodes;bool legacy=prepared.Graph is null && nodes.All(n=>n.Node.WideToolVersion==0);
  for(int y=0;y<h;y++){token.ThrowIfCancellationRequested();for(int x=0;x<w;x++){
   var p=g.SourceTuple((left+x+.5)/size.Width,(top+y+.5)/size.Height,(double)oriented.Width/oriented.Height);
   double sx=p.X*oriented.Width-.5,sy=p.Y*oriented.Height-.5;int x0=(int)Math.Floor(sx),y0=(int)Math.Floor(sy);double fx=sx-x0,fy=sy-y0;
   for(int c=0;c<3;c++){
    double Read(int ox,int oy){if(ox<0||oy<0||ox>=oriented.Width||oy>=oriented.Height)return 0;int iw=m.Image.Width,ih=m.Image.Height;var (ax,ay)=m.Image.Orientation switch{2=>(iw-1-ox,oy),3=>(iw-1-ox,ih-1-oy),4=>(ox,ih-1-oy),5=>(oy,ox),6=>(oy,ih-1-ox),7=>(iw-1-oy,ih-1-ox),8=>(iw-1-oy,ox),_=>(ox,oy)};return m.Image.Rgb32.Span[(ay*iw+ax)*3+c];}
    double value=g.Version==2?(Read(x0,y0)*(1-fx)+Read(x0+1,y0)*fx)*(1-fy)+(Read(x0,y0+1)*(1-fx)+Read(x0+1,y0+1)*fx)*fy:Read(Math.Clamp((int)(p.X*oriented.Width),0,oriented.Width-1),Math.Clamp((int)(p.Y*oriented.Height),0,oriented.Height-1));

    if(legacy)foreach(var item in nodes){double amount=item.Node.Opacity*(item.Mask?.Invoke(p.X,p.Y)??1);double ev=item.Node.NumericParameters.GetValueOrDefault("exposure");value+=value*(Math.Pow(2,ev)-1)*amount;}
    data[(y*w+x)*3+c]=(float)value;
   }
   int i=(y*w+x)*3;
   if(prepared.Graph is {} graph)
   {
    if(!applyGraph)continue;
    graph.Evaluate(new(data[i],data[i+1],data[i+2]),p.X,p.Y,scratch,proxy,(top+y)*size.Width+left+x).CopyTo(data.Slice(i,3));
    continue;
   }
   var valueRgb=new ColorVector3(data[i],data[i+1],data[i+2]);if(!legacy)foreach(var item in nodes){double amount=item.Node.Opacity*(item.Mask?.Invoke(p.X,p.Y)??1);var effect=item.Tool.Apply(valueRgb);valueRgb=new(valueRgb.X+(effect.X-valueRgb.X)*amount,valueRgb.Y+(effect.Y-valueRgb.Y)*amount,valueRgb.Z+(effect.Z-valueRgb.Z)*amount);}data[i]=(float)valueRgb.X;data[i+1]=(float)valueRgb.Y;data[i+2]=(float)valueRgb.Z;
  }}
 }
 public static HighBitDepthImageBuffer ProxyMaster(ProfessionalRawMaster m,int edge,CancellationToken token)
 {
  double scale=Math.Min(1,edge/(double)Math.Max(m.Image.Width,m.Image.Height));int w=Math.Max(1,(int)Math.Round(m.Image.Width*scale)),h=Math.Max(1,(int)Math.Round(m.Image.Height*scale));var data=new float[w*h*3];double rx=m.Image.Width/(double)w,ry=m.Image.Height/(double)h;
  Parallel.For(0,h,new ParallelOptions{CancellationToken=token,MaxDegreeOfParallelism=4},y=>{var sums=new double[w*3];double ya=y*ry,yb=(y+1)*ry;for(int sy=(int)ya;sy<Math.Min(m.Image.Height,(int)Math.Ceiling(yb));sy++){double wy=Math.Min(yb,sy+1)-Math.Max(ya,sy);for(int sx=0;sx<m.Image.Width;sx++)for(int x=(int)(sx/rx);x<=Math.Min(w-1,(int)((sx+1)/rx));x++){double weight=wy*Math.Max(0,Math.Min(sx+1,(x+1)*rx)-Math.Max(sx,x*rx));for(int c=0;c<3;c++)sums[x*3+c]+=m.Image.Rgb32.Span[(sy*m.Image.Width+sx)*3+c]*weight;}}for(int i=0;i<sums.Length;i++)data[y*w*3+i]=(float)(sums[i]/(rx*ry));});return new(w,h,data,"32f",Space,m.Image.Orientation);
 }
 public static bool RequiresExactPreview(ProfessionalRawMaster m,ProfessionalRawDefinition d)=>
  LinearGraphV8.IsActive(d)
   ? d.Geometry is {StraightenDegrees:not 0} || d.LocalEdits!.Stack.Nodes.Any(n=>n.LocalMask?.Strokes.Any(s=>s.Radius<.02||s.Feather<.3)==true)
   : !WidePreviewSafety.CanApproximate(d)||WidePreviewSafety.SourceHasHighFrequencyBoundary(m.Image);
 public static HighBitDepthImageBuffer InteractivePreview(ProfessionalRawMaster m,ProfessionalRawDefinition d,HighBitDepthImageBuffer? basis,int edge,CancellationToken token,GraphInteractiveCache? cache=null){if(RequiresExactPreview(m,d))return Preview(m,d,edge,token);if(basis is null)throw new InvalidOperationException("Safe proxy requires a frozen base");return Preview(m with{Image=basis},d,edge,token,cache);}
 public static HighBitDepthImageBuffer FastPreview(ProfessionalRawMaster m,ProfessionalRawDefinition d,HighBitDepthImageBuffer basis,int edge,CancellationToken token)=>Preview(m with{Image=basis},d,edge,token);
 public static HighBitDepthImageBuffer Preview(ProfessionalRawMaster m,ProfessionalRawDefinition d,int edge,CancellationToken token,GraphInteractiveCache? cache=null)
 {
  var prepared=Prepare(m,d,token);var size=ProfessionalRawLocalRenderer.Size(m,d);double scale=edge>0?Math.Min(1,edge/(double)Math.Max(size.Width,size.Height)):1;int w=Math.Max(1,(int)Math.Round(size.Width*scale)),h=Math.Max(1,(int)Math.Round(size.Height*scale));var averaged=new float[w*h*3];double rx=size.Width/(double)w,ry=size.Height/(double)h;
  // GPU only after source geometry sampling, before the existing ICC display transform.
  // Whole-image downsampling remains CPU: applying a nonlinear graph after averaging is not equivalent.
  if(LinearGraphCompute.IsRegistered&&w==size.Width&&h==size.Height&&w*h>=65536&&prepared.Graph?.ComputePlan is not null)
  {
   try
   {
   using var hold=StudioGlobalResources.ReserveWork(checked((long)w*h*24));
   Parallel.For(0,h,new ParallelOptions{CancellationToken=token,MaxDegreeOfParallelism=4},y=>
    FillRegion(m,prepared,0,y,w,1,averaged.AsSpan(y*w*3,w*3),token,null,applyGraph:false));
   if(LinearGraphCompute.TryExecute(prepared.Graph,averaged,token,out var computed))
   {
    using var gpuCms=new LcmsRgbEngine();using var gpuTransform=gpuCms.CreateTransform(d.ColorState!.Working,gpuCms.StandardProfile("sRGB"));
    return new(w,h,gpuTransform.Convert(computed!,token),"32f","sRGB",1);
   }
   }
   catch(StudioBudgetException){/* Additional GPU staging was not admitted; retain the CPU row path. */}
  }
  using var proxy=prepared.Graph?.BeginProxy(m,d,cache,size.Width,size.Height);
  // Every worker owns one source row and one accumulator. A whole downsample band
  // can be as large as the original frame for tiny previews. Keep scratch O(width).
  int workers=Math.Min(h,4);
  Parallel.For(0,workers,new ParallelOptions{CancellationToken=token,MaxDegreeOfParallelism=workers},worker=>
  {
   var row=new float[checked(size.Width*3)];
   var sums=new double[w*3];
   for(int py=worker;py<h;py+=workers)
   {
    token.ThrowIfCancellationRequested();
    Array.Clear(sums);
    double ya=py*ry,yb=(py+1)*ry;
    int top=(int)ya,bottom=Math.Min(size.Height,(int)Math.Ceiling(yb));
    for(int sy=top;sy<bottom;sy++)
    {
     FillRegion(m,prepared,0,sy,size.Width,1,row,token,proxy);
     double wy=Math.Max(0,Math.Min(sy+1,yb)-Math.Max(sy,ya));
     for(int sx=0;sx<size.Width;sx++)
      for(int px=(int)(sx/rx);px<=Math.Min(w-1,(int)((sx+1)/rx));px++)
      {
       double wx=Math.Max(0,Math.Min(sx+1,(px+1)*rx)-Math.Max(sx,px*rx));
       if(wx<=0)continue;
       for(int c=0;c<3;c++)sums[px*3+c]+=row[sx*3+c]*wx*wy;
      }
    }
    for(int i=0;i<sums.Length;i++)averaged[py*w*3+i]=(float)(sums[i]/(rx*ry));
   }
  });
  proxy?.Publish(token);
  using var cms=new LcmsRgbEngine();using var t=cms.CreateTransform(d.ColorState!.Working,cms.StandardProfile("sRGB"));return new(w,h,t.Convert(averaged,token),"32f","sRGB",1);

 }
}
