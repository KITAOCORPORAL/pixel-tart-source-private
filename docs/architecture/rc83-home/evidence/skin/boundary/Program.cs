using System.Numerics;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using MathNet.Numerics.IntegralTransforms;
var raw=args[0];var root=args[1];if(Directory.Exists(root))throw new IOException("Output exists");Directory.CreateDirectory(root);
const string expected="5F1F9B5B7899D983042CA038E7718B4EF6BB9D0F54CE05C15B66BF86316C02DD";
if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(raw)))!=expected)throw new Exception("Wrong authorized input");
if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(Fourier).Assembly.Location)))!="83B41A608E438409D6520D01124F52F57409E229791C0E074E315ACE7D9F4134")throw new Exception("MathNet assembly identity");
void Save(string path,float[] a)=>File.WriteAllBytes(Path.Combine(root,path),MemoryMarshal.AsBytes(a.AsSpan()).ToArray());
float[] Synthetic(int w,int h){var a=new float[w*h*3];double[] bands=[.18,.4,.65,.85,.96];for(int y=0;y<h;y++)for(int x=0;x<w;x++){var c=x>=w-64?0:.06;var texture=.009*Math.Sin(2*Math.PI*x/7)*Math.Cos(2*Math.PI*y/9)+.004*((x+y)%2==0?1:-1);var l=bands[y/48]+texture;var rgb=OklabColorSpace.ToSrgbGamutMappedFloat(new(l,Math.Cos(Math.PI/4)*c,Math.Sin(Math.PI/4)*c));int i=(y*w+x)*3;a[i]=(float)rgb.R;a[i+1]=(float)rgb.G;a[i+2]=(float)rgb.B;}return a;}
var pipeline=new RawMatchTiff16ProductPipeline(new LibRawDecoder());using var master=await pipeline.DecodeMasterAsync(raw);using var proxy=pipeline.PreviewMaster(master,800);
var cases=new[]{("synthetic",512,240,Synthetic(512,240)),("authorized-raw",proxy.Width,proxy.Height,proxy.Rgb32.ToArray())};var reports=new List<object>();
foreach(var (name,w,h,rgb) in cases){Save(name+"-input.f32",rgb);var lab=new OklabColor[w*h];for(int i=0;i<lab.Length;i++)lab[i]=OklabColorSpace.FromSrgb(rgb[3*i],rgb[3*i+1],rgb[3*i+2]);var l=lab.Select(v=>v.L).ToArray();var timer=System.Diagnostics.Stopwatch.StartNew();int rad=Math.Max(1,(int)Math.Round(50d*Math.Max(w,h)/1600));int sr=Math.Max(1,(int)Math.Round(25d*Math.Max(w,h)/1600));var filter=new FftMeans(w,h,rad);var basis=filter.Guided(l,l,.01);double Smooth(double lo,double hi,double v){v=Math.Clamp((v-lo)/(hi-lo),0,1);return v*v*(3-2*v);}
var smoothFilter=new FftMeans(w,h,sr);var lowA=smoothFilter.Blur(smoothFilter.Blur(lab.Select(v=>v.A).ToArray()));var lowB=smoothFilter.Blur(smoothFilter.Blur(lab.Select(v=>v.B).ToArray()));var weights=new double[l.Length];var delta=new double[l.Length];for(int i=0;i<l.Length;i++){var hue=Math.Atan2(lowB[i],lowA[i])*180/Math.PI;var dist=Math.Abs((hue-45+540)%360-180);weights[i]=(1-Smooth(35,55,dist))*Smooth(.015,.05,Math.Sqrt(lowA[i]*lowA[i]+lowB[i]*lowB[i]))*Smooth(.08,.3,basis[i])*(1-Smooth(.9,1,basis[i]));delta[i]=weights[i]*(.65-basis[i]);}
var correction=smoothFilter.Blur(smoothFilter.Blur(delta));Save(name+"-base.f32",basis.Select(v=>(float)v).ToArray());Save(name+"-correction.f32",correction.Select(v=>(float)v).ToArray());
foreach(int amount in new[]{0,30,50,70}){var output=new float[rgb.Length];for(int i=0;i<l.Length;i++){if(amount==0||weights[i]==0){rgb.AsSpan(3*i,3).CopyTo(output.AsSpan(3*i,3));continue;}var d=Math.Abs((Math.Atan2(lab[i].B,lab[i].A)*180/Math.PI-45+540)%360-180);
var support=Smooth(.0005,.008,lab[i].Chroma)*(1-Smooth(35,55,d)*Smooth(.10,.15,lab[i].Chroma));
if(support==0){rgb.AsSpan(3*i,3).CopyTo(output.AsSpan(3*i,3));continue;}
var value=OklabColorSpace.ToSrgbGamutMappedFloat(lab[i] with{L=l[i]+amount/100d*correction[i]*support*Smooth(0,.1,weights[i])});output[3*i]=(float)value.R;output[3*i+1]=(float)value.G;output[3*i+2]=(float)value.B;}Save(name+"-math-"+amount+".f32",output);}
reports.Add(new{name,w,h,ms=timer.Elapsed.TotalMilliseconds,radius=rad,smoothRadius=sr,epsilon=.01});}
File.WriteAllText(Path.Combine(root,"run.json"),JsonSerializer.Serialize(new{rawSha256=expected,mathNetVersion=typeof(Fourier).Assembly.GetName().Version!.ToString(),mathNetSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(Fourier).Assembly.Location))),rows=reports,scope="Independent full scalar guided regression and final encoded sRGB gamut output via MathNet FFT neighborhood means and skin_version=201 original color gate; not upstream darktable/RT execution"}));
if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(raw)))!=expected)throw new Exception("Source changed");
sealed class FftMeans{
readonly int w,h,nw,nh,r;readonly Complex[] kernel;readonly double[] counts;
public FftMeans(int width,int height,int radius){w=width;h=height;r=radius;nw=Pow(w+2*r);nh=Pow(h+2*r);kernel=new Complex[nw*nh];for(int y=0;y<=2*r;y++)for(int x=0;x<=2*r;x++)kernel[y*nw+x]=Complex.One;Transform(kernel,false);counts=Convolve(Enumerable.Repeat(1d,w*h).ToArray());}
static int Pow(int n){int p=1;while(p<n)p*=2;return p;}
void Transform(Complex[] data,bool inverse){var row=new Complex[nw];var col=new Complex[nh];for(int y=0;y<nh;y++){Array.Copy(data,y*nw,row,0,nw);if(inverse)Fourier.Inverse(row,FourierOptions.Matlab);else Fourier.Forward(row,FourierOptions.Matlab);Array.Copy(row,0,data,y*nw,nw);}for(int x=0;x<nw;x++){for(int y=0;y<nh;y++)col[y]=data[y*nw+x];if(inverse)Fourier.Inverse(col,FourierOptions.Matlab);else Fourier.Forward(col,FourierOptions.Matlab);for(int y=0;y<nh;y++)data[y*nw+x]=col[y];}}
double[] Convolve(double[] src){var data=new Complex[nw*nh];for(int y=0;y<h;y++)for(int x=0;x<w;x++)data[y*nw+x]=src[y*w+x];Transform(data,false);for(int i=0;i<data.Length;i++)data[i]*=kernel[i];Transform(data,true);var output=new double[w*h];for(int y=0;y<h;y++)for(int x=0;x<w;x++)output[y*w+x]=data[(y+r)*nw+x+r].Real;return output;}
public double[] Blur(double[] src)=>Mean(src);
double[] Mean(double[] src){var o=Convolve(src);for(int i=0;i<o.Length;i++)o[i]/=counts[i];return o;}
public double[] Guided(double[] guide,double[] src,double eps){var mi=Mean(guide);var mp=Mean(src);var ii=Mean(guide.Select(v=>v*v).ToArray());var ip=Mean(guide.Zip(src,(a,b)=>a*b).ToArray());var a=new double[src.Length];var b=new double[src.Length];for(int i=0;i<a.Length;i++){a[i]=(ip[i]-mi[i]*mp[i])/(Math.Max(0,ii[i]-mi[i]*mi[i])+eps);b[i]=mp[i]-a[i]*mi[i];}var ma=Mean(a);var mb=Mean(b);return ma.Zip(guide,(v,g)=>v*g).Zip(mb,(v,t)=>v+t).ToArray();}
}
