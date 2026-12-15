using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;
namespace RAWSelectionAssistant.Core.Services.Projects;
/// <summary>Default-off research variant. Converts the existing clipped LibRaw RGB16 master, never recovers clipped sensor data.</summary>
public sealed record RawWideOutputV1(int Version=1,string InputDomain="LibRaw021ProPhotoD65MatrixV1",string Conversion="LCMS212RelativeD65ToLinearROMMD50V1")
{
 public RawWideOutputV1 Validate(){if(Version!=1||InputDomain!="LibRaw021ProPhotoD65MatrixV1"||Conversion!="LCMS212RelativeD65ToLinearROMMD50V1")throw new InvalidDataException("Unknown RAW wide output research version");return this;}
 public static ProfessionalRawDefinition BaseDefinition(ProfessionalRawDefinition d)=>d with{RawWideOutput=null,ColorState=null,LocalEdits=null,Geometry=null};
 public static ProfessionalRawMaster ConvertMaster(ProfessionalRawMaster master,ProfessionalRawDefinition definition,CancellationToken token=default)
 {
  ProfessionalRawPipeline.ValidateMaster(master,BaseDefinition(definition));
  token.ThrowIfCancellationRequested();
  // Public callers can be editing another variant backed by this same immutable master.
  return ConvertDecodedPixels(master.Image.Rgb32.ToArray(),master.Image.Width,master.Image.Height,
   master.Image.Orientation,master.Contract,definition,token,master.Image.Metadata);
 }

 internal static ProfessionalRawMaster ConvertDecodedPixels(float[] pixels,int width,int height,ushort orientation,
  ProfessionalRawContract contract,ProfessionalRawDefinition definition,CancellationToken token,
  RAWSelectionAssistant.Core.Models.RawImageMetadata? metadata=null)
 {
  definition.Validate();
  if(definition.RawWideOutput is null || definition.ColorState?.Version!=2 || contract.DecodeKey!=BaseDefinition(definition).DecodeKey ||
   pixels.Length!=checked(width*height*3)) throw new InvalidDataException("Explicit RAW wide state required");
  using var cms=new LcmsRgbEngine();
  var source=cms.StandardProfile("LibRawProPhotoD65LinearV1");
  if(definition.ColorState.Input.Sha256!=source.Sha256)throw new InvalidDataException("RAW source profile does not match frozen LibRaw matrix");
  using var transform=cms.CreateTransform(source,definition.ColorState.Working);
  if(definition.ExposureEv!=0)
  {
   var gain=Math.Pow(2,definition.ExposureEv);
   for(int i=0;i<pixels.Length;i++){if((i&65535)==0)token.ThrowIfCancellationRequested();pixels[i]=(float)(pixels[i]*gain);}
  }
  transform.ConvertOwned(pixels,token);
  return new(new HighBitDepthImageBuffer(width,height,pixels,"32f",DocumentWorkingRendererV2.Space,orientation,metadata),
   contract with{DecodeKey=definition.DecodeKey,OutputSpace=DocumentWorkingRendererV2.Space,Gamma="linear gamma1 D50",Characterization="RawWideOutputV1: existing LibRaw RGB16 -> exact derived D65 matrix ICC -> LCMS D50 linear working; frontend clipping retained, no C1 profile"});
 }
}
