using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;

var directory=args[0];
using var project=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory,"candidate.ptstudio.json")));
var target=project.RootElement.GetProperty("targets").EnumerateArray().Single();
var variant=target.GetProperty("activeEditVersionId").GetGuid();
var definition=target.GetProperty("editVersions").EnumerateArray().Single(v=>v.GetProperty("id").GetGuid()==variant).GetProperty("rawDefinition")
    .Deserialize<ProfessionalRawDefinition>(new JsonSerializerOptions{PropertyNameCaseInsensitive=true})!;
var raw=await new ProfessionalRawDecoder().DecodeAsync(target.GetProperty("path").GetString()!,RawWideOutputV1.BaseDefinition(definition));
using var rawImage=raw.Image;
var master=RawWideOutputV1.ConvertMaster(raw,definition);
using var image=master.Image;
var (width,height)=ProfessionalRawPipeline.OutputSize(master,definition);
const int edge=512;
int x=(width-edge)/2, y=(height-edge)/2;
using var cms=new LcmsRgbEngine();
using var toDisplay=cms.CreateTransform(definition.ColorState!.Working,cms.StandardProfile("sRGB"));
object Render(string name,ProfessionalRawDefinition recipe)
{
    using var region=ProfessionalRawPipeline.RenderRegion(master,recipe,x,y,edge,edge);
    using var rgb=new HighBitDepthImageBuffer(edge,edge,toDisplay.Convert(region.Rgb32.Span,CancellationToken.None),"32f","sRGB");
    var codes=rgb.ToVisualRgb24().Rgb24.ToArray();
    var file=Path.Combine(directory,name+".png");
    var encoder=new PngBitmapEncoder();
    encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(edge,edge,96,96,PixelFormats.Rgb24,null,codes,edge*3)));
    using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write))encoder.Save(output);
    return new {name,meanSrgbCode=codes.Average(c=>(double)c),pixelSha256=Convert.ToHexString(SHA256.HashData(codes))};
}
var rows=new[]{Render("detail-before-100pct",definition with{LocalEdits=null}),Render("detail-after-100pct",definition)};
File.WriteAllText(Path.Combine(directory,"details.json"),JsonSerializer.Serialize(new{width,height,x,y,cropWidth=edge,cropHeight=edge,nativePixelScale=1,rows},new JsonSerializerOptions{WriteIndented=true}));
