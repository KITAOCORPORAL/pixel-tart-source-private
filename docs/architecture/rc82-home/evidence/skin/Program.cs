using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Core.Services.Export;
var root=args[1];if(Directory.Exists(root))throw new IOException("Fresh isolated output required");Directory.CreateDirectory(root);
void Need(bool c,string m){if(!c)throw new InvalidDataException(m);}
string Hash(ReadOnlySpan<float> p)=>Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(p)));
ColorAdjustmentStackNode Node(int uniformity)=>new(Guid.NewGuid(),ColorStudioNodeType.SkinTone,"Existing skin tool",NumericParameters:new Dictionary<string,double>{{"center_hue",45},{"hue_width",35},{"feather",20},{"target_hue",45},{"target_chroma",.06},{"target_lightness",.65},{"hue_uniformity",0},{"chroma_uniformity",0},{"lightness_uniformity",uniformity}});
var sw=Stopwatch.StartNew();var data=new float[512*240*3];double[] zones=[.18,.4,.65,.85,.96];
for(int y=0;y<240;y++)for(int x=0;x<512;x++)
{
 int band=y/48;double texture=.009*Math.Sin(2*Math.PI*x/7)*Math.Cos(2*Math.PI*y/9)+.004*((x+y)%2==0?1:-1);
 double l=zones[band]+texture;double chroma=.06;
 // A neutral control strip is protected by the existing chroma gate.
 if(x>=448)chroma=0;
 var rgb=OklabColorSpace.ToSrgbGamutMappedFloat(new(l,Math.Cos(Math.PI/4)*chroma,Math.Sin(Math.PI/4)*chroma));int at=(y*512+x)*3;data[at]=(float)rgb.R;data[at+1]=(float)rgb.G;data[at+2]=(float)rgb.B;
}
using var synthetic=new HighBitDepthImageBuffer(512,240,data);var rawHash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[0])));var decoder=new RawMatchTiff16ProductPipeline(new LibRawDecoder());using var master=await decoder.DecodeMasterAsync(args[0]);using var proxy=decoder.PreviewMaster(master,800);
var rows=new List<object>();
foreach(var (name,input) in new[]{("synthetic",synthetic),("authorized-raw",proxy)})
{
 var originalHash=Hash(input.Rgb32.Span);File.WriteAllBytes(Path.Combine(root,name+"-before.rgb"),input.ToVisualRgb24().Rgb24.ToArray());
 for(int amount=0;amount<=70;amount=amount==0?30:amount+20)
 {
  var node=Node(amount);var clock=Stopwatch.StartNew();using var output=ColorStudioToolProcessor.Apply(input,node);var ms=clock.Elapsed.TotalMilliseconds;
  Need(output.Rgb32.Span.ToArray().All(float.IsFinite),"Nonfinite skin output");if(amount==0)Need(input.Rgb32.Span.SequenceEqual(output.Rgb32.Span),"Zero uniformity identity");
  var read=JsonSerializer.Deserialize<ColorAdjustmentStackNode>(JsonSerializer.Serialize(node))!;using var again=ColorStudioToolProcessor.Apply(input,read);Need(output.Rgb32.Span.SequenceEqual(again.Rgb32.Span),"Recipe reload mismatch");
  File.WriteAllBytes(Path.Combine(root,name+"-"+amount+".rgb"),output.ToVisualRgb24().Rgb24.ToArray());
  var segments=new List<object>();
  for(int zone=0;zone<5;zone++)
  {
   var beforeL=new List<double>();var afterL=new List<double>();double changes=0,roughIn=0,roughOut=0;int changed=0,edgeCount=0;double maxDelta=0;int clippedBefore=0,clippedAfter=0;
   for(int y=0;y<input.Height;y++)for(int x=0;x<input.Width;x++)
   {
    int at=(y*input.Width+x)*3;var a=OklabColorSpace.FromSrgb(input.Rgb32.Span[at],input.Rgb32.Span[at+1],input.Rgb32.Span[at+2]);var b=OklabColorSpace.FromSrgb(output.Rgb32.Span[at],output.Rgb32.Span[at+1],output.Rgb32.Span[at+2]);
    bool include=name=="synthetic"?y/48==zone&&x<440:a.L>=(new[]{0.0,.3,.55,.8,.9})[zone]&&a.L<(new[]{.3,.55,.8,.9,1.01})[zone];if(!include)continue;
    beforeL.Add(a.L);afterL.Add(b.L);double delta=Math.Abs(b.L-a.L);changes+=delta;maxDelta=Math.Max(maxDelta,delta);if(delta>1e-7)changed++;
    if(input.Rgb32.Span.Slice(at,3).ToArray().Any(v=>v>=1))clippedBefore++;if(output.Rgb32.Span.Slice(at,3).ToArray().Any(v=>v>=1))clippedAfter++;
    if(x>0)
    {
     var prev=OklabColorSpace.FromSrgb(input.Rgb32.Span[at-3],input.Rgb32.Span[at-2],input.Rgb32.Span[at-1]);var next=OklabColorSpace.FromSrgb(output.Rgb32.Span[at-3],output.Rgb32.Span[at-2],output.Rgb32.Span[at-1]);
     roughIn+=(a.L-prev.L)*(a.L-prev.L);roughOut+=(b.L-next.L)*(b.L-next.L);edgeCount++;
    }
   }
   double Sd(List<double> v){if(v.Count==0)return 0;double mean=v.Average();return Math.Sqrt(v.Average(x=>(x-mean)*(x-mean)));}
   segments.Add(new{zone,count=beforeL.Count,changed,meanLBefore=beforeL.Count>0?beforeL.Average():0,meanLAfter=afterL.Count>0?afterL.Average():0,sdBefore=Sd(beforeL),sdAfter=Sd(afterL),meanAbsDelta=beforeL.Count>0?changes/beforeL.Count:0,maxDelta,textureRmsBefore=edgeCount>0?Math.Sqrt(roughIn/edgeCount):0,textureRmsAfter=edgeCount>0?Math.Sqrt(roughOut/edgeCount):0,textureRatio=roughIn>0?Math.Sqrt(roughOut/roughIn):1,clippedBefore,clippedAfter});
  }
  double controlMax=0;if(name=="synthetic")for(int y=0;y<input.Height;y++)for(int x=448;x<512;x++)for(int c=0;c<3;c++){int at=(y*512+x)*3+c;controlMax=Math.Max(controlMax,Math.Abs(input.Rgb32.Span[at]-output.Rgb32.Span[at]));}Need(controlMax==0,"Neutral controls changed");
  var file=Path.Combine(root,name+"-"+amount+".tif");await AtomicTiffWriter.WriteRgb48Async(file,output,new(TiffBitDepth.Sixteen),overwrite:false);using var stream=File.OpenRead(file);var tiff=TiffStreamValidator.Validate(stream);Need(tiff.Width==input.Width&&tiff.Height==input.Height,"TIFF dimensions");
  rows.Add(new{name,amount,input.Width,input.Height,ms,inputHash=originalHash,outputHash=Hash(output.Rgb32.Span),saveReloadExact=true,neutralControlMaximum=controlMax,segments,tiff=new{tiff.BitsPerSample,tiff.Width,tiff.Height,tiff.PixelSha256,iccBytes=tiff.IccProfile.Length}});
 }
 Need(Hash(input.Rgb32.Span)==originalHash,"Input buffer changed");
}
Need(rawHash==Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[0]))),"Original changed");
File.WriteAllText(Path.Combine(root,"result.json"),JsonSerializer.Serialize(new{status="PASS",rawHash,coreSha=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(ColorStudioToolProcessor).Assembly.Location))),rows,elapsedMs=sw.Elapsed.TotalMilliseconds,scope="Unchanged existing encoded-sRGB SkinTone CPU algorithm; synthetic OKLab fabric texture/neutral control and authorized cat RAW stimulus, not human skin quality, PV8 skin or C1 parity"},new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine("SKIN_EXISTING_PASS");
