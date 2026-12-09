using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Services;

if (args.Length != 3) return 2;
var package=Path.GetFullPath(args[0]);var input=Path.GetFullPath(args[1]);var output=Path.GetFullPath(args[2]);
var nativePath=Path.Combine(package,"raw_r.dll");NativeLibrary.Load(nativePath);
static string Sha(string path) { using var bytes=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(); }
var loaded=typeof(RawMatchTiff16ProductPipeline).Assembly.Location;var core=Path.Combine(package,"RAWSelectionAssistant.Core.dll");
if (Sha(loaded)!=Sha(core)) throw new InvalidDataException("Loaded core differs from this package");
var pipeline=new RawMatchTiff16ProductPipeline(new LibRawDecoder());var master=await pipeline.DecodeFrozenMasterAsync(input);using var owned=master.Image;
var icc=StudioQuickExport.SrgbProfileBytes();
foreach(var (label,ev) in new[]{("neutral",0d),("approved",1.25d),("dark",-1.5d)})
{
    ColorAdjustmentStack? stack=ev==0?null:new([new(Guid.Parse("d57211ef-1677-4382-80da-b47bf2630637"),ColorStudioNodeType.BasicTone,"基础与 HDR 影调",NumericParameters:new Dictionary<string,double>{{"exposure",ev}})],ProcessingVersion:2);
    await pipeline.ExportAsync(master,Path.Combine(output,label+".tif"),null,stack,outputIcc:icc);
}
var receipt=new {packageVersion=FileVersionInfo.GetVersionInfo(Path.Combine(package,"KitaoPhotoSelector.exe")).ProductVersion,coreSHA256=Sha(core),nativeLibRawSHA256=Sha(nativePath),rawSHA256=Sha(input),master.Image.Width,master.Image.Height,master.Image.Orientation,master.Image.SourceBitDepth,master.Image.WorkingColorSpace};
File.WriteAllText(Path.Combine(output,"api.json"),JsonSerializer.Serialize(receipt,new JsonSerializerOptions{WriteIndented=true}));return 0;
