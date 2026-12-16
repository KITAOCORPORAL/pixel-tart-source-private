using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Security.Cryptography;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;
var root=args[1];if(Directory.Exists(root))throw new IOException("Fresh root required");Directory.CreateDirectory(root);
using var cms=new LcmsRgbEngine();var d=new ProfessionalRawDefinition{RawWideOutput=new(),ColorState=new(cms.StandardProfile("LibRawProPhotoD65LinearV1"),cms.StandardProfile(LinearGraphV8.Romm),cms.StandardProfile("sRGB"),Version:2)};
var master=await new ProfessionalRawDecoder().DecodeAsync(args[0],d);using var owner=master.Image;
var samples=new List<float>();for(int i=0;i<master.Image.Rgb32.Length/3;i+=157){samples.AddRange(master.Image.Rgb32.Span.Slice(i*3,3).ToArray());}
samples.AddRange(new float[]{-.2f,.18f,1.3f,0,0,0,1,.02f,0,1,0,.02f,1,.75f,.75f,1,1,1,4,3,2});var data=samples.ToArray();File.WriteAllBytes(Path.Combine(root,"samples.bin"),MemoryMarshal.AsBytes(data.AsSpan()).ToArray());
var values=new Dictionary<string,double>{{"keyVersion",1},{"keyHueOn",1},{"keyHue",358},{"keyRadius",12},{"keySoft",10},{"keySOn",1},{"keySLow",.2},{"keySHigh",.9},{"keySSoft",.2},{"keyYOn",1},{"keyLow",.1},{"keyHigh",.7},{"keyFeather",.2}};
var rows=new List<object>();foreach(bool invert in new[]{false,true})
{
 values["keyInvert"]=invert?1:0;var q=new LinearQualifierV1(values,new(.2126f,.7152f,.0722f));var weights=new float[data.Length/3];for(int i=0;i<weights.Length;i++)weights[i]=q.Weight(new(data.AsSpan(i*3,3)));var name=invert?"inverse.bin":"normal.bin";File.WriteAllBytes(Path.Combine(root,name),MemoryMarshal.AsBytes(weights.AsSpan()).ToArray());rows.Add(new{invert,file=name});
}
File.WriteAllText(Path.Combine(root,"manifest.json"),JsonSerializer.Serialize(new{rawSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[0]))),count=data.Length/3,values,luma=new[]{.2126,.7152,.0722},rows},new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine("QUALIFIER_SAMPLES_READY");
