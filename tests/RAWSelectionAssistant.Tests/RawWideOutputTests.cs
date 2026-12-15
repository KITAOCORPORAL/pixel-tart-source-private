using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;
using RAWSelectionAssistant.Core.Services.Projects;
namespace RAWSelectionAssistant.Tests;
[TestClass]public sealed class RawWideOutputTests
{
 public static ProfessionalRawMaster Master(ProfessionalRawDefinition d,int w=12,int h=8){var data=Enumerable.Range(0,w*h*3).Select(i=>new[]{.9f,.02f,.05f,.02f,.8f,.04f,.05f,.02f,.95f,.18f,.18f,.18f}[i%12]).ToArray();return new(new HighBitDepthImageBuffer(w,h,data,"16",ProfessionalRawPipeline.WorkingSpace),new("Synthetic","test","Bayer",new string('a',64),d.DecodeKey,[1,1,1,1],[1,1,1,1],[1,0,0,0,0,1,0,0,0,0,1,0],65535));}
 public static ProfessionalRawDefinition Definition(string output="ProPhotoRGB"){using var cms=new LcmsRgbEngine();return new ProfessionalRawDefinition{RawWideOutput=new(),ColorState=new(cms.StandardProfile("LibRawProPhotoD65LinearV1"),cms.StandardProfile("LinearProPhotoD50V2"),cms.StandardProfile(output),Version:2)};}
 [TestMethod]public void DefaultOldDefinitionUnchangedWideMasterBypassesDisplayAndPreservesExtendedValues()
 {
  var old=new ProfessionalRawDefinition();var m=Master(old);using var legacy=ProfessionalRawPipeline.Render(m,old);var d=Definition();var wide=RawWideOutputV1.ConvertMaster(m,d);using var owner=wide.Image;using var result=ProfessionalRawPipeline.RenderRegion(wide,d,0,0,wide.Image.Width,wide.Image.Height);CollectionAssert.AreEqual(wide.Image.Rgb32.ToArray(),result.Rgb32.ToArray());Assert.IsFalse(result.Rgb32.Span.SequenceEqual(legacy.Rgb32.Span));Assert.AreEqual(DocumentWorkingRendererV2.Space,result.WorkingColorSpace);Assert.IsFalse(JsonSerializer.Serialize(old).Contains("RawWideOutput"));CollectionAssert.AreEqual(legacy.Rgb32.ToArray(),ProfessionalRawPipeline.Render(m,old).Rgb32.ToArray());var read=JsonSerializer.Deserialize<ProfessionalRawDefinition>(JsonSerializer.Serialize(d))!;Assert.AreEqual(d.DecodeKey,read.DecodeKey);Assert.Throws<InvalidDataException>(()=>ProfessionalRawPipeline.ValidateMaster(m,d));
 }
 [TestMethod]public void D65ProfileNeutralAdaptsToD50AndDoesNotRoundtripThroughSrgb()
 {
  using var cms=new LcmsRgbEngine();var source=cms.StandardProfile("LibRawProPhotoD65LinearV1");var working=cms.StandardProfile("LinearProPhotoD50V2");using var transform=cms.CreateTransform(source,working);var values=new float[]{.18f,.18f,.18f,1,1,1,-.1f,.3f,1.2f,.9f,.02f,.05f};var converted=transform.Convert(values);for(int i=0;i<6;i++)Assert.AreEqual(values[i],converted[i],.0005);using var toSrgb=cms.CreateTransform(working,cms.StandardProfile("sRGB"));using var fromSrgb=cms.CreateTransform(cms.StandardProfile("sRGB"),working);var through=fromSrgb.Convert(toSrgb.Convert(converted));Assert.IsTrue(converted.All(float.IsFinite));var output=Environment.GetEnvironmentVariable("KITAO_RAW_WIDE_EVIDENCE");if(output is not null){Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"PROFILE_NUMERICS.json"),JsonSerializer.Serialize(new{input=values,linearD50=converted,viaSrgb=through,inputProfile=source.Sha256,workingProfile=working.Sha256,CalibrationEligible=false},new JsonSerializerOptions{WriteIndented=true}));}
 }
 [TestMethod]
 public void WideTransformReusesScratchAcrossBlocksPreservesBorrowedSourceAndLastPixel()
 {
  var d=Definition() with{ExposureEv=.75};
  var raw=Master(RawWideOutputV1.BaseDefinition(d),137,83);using var owner=raw.Image;
  var original=raw.Image.Rgb32.ToArray();
  using var cms=new LcmsRgbEngine();
  using var transform=cms.CreateTransform(d.ColorState!.Input,d.ColorState.Working);
  var gain=Math.Pow(2,d.ExposureEv);
  // Four distinct triples repeat. This single native call is shorter than one block.
  var one=transform.Convert(original.Take(12).Select(v=>(float)(v*gain)).ToArray());
  var wide=RawWideOutputV1.ConvertMaster(raw,d); using var image=wide.Image;
  CollectionAssert.AreEqual(original,raw.Image.Rgb32.ToArray());
  for(int i=0;i<original.Length;i++)Assert.AreEqual(one[i%12],image.Rgb32.Span[i]);
  Assert.Throws<OperationCanceledException>(()=>RawWideOutputV1.ConvertMaster(raw,d,new(true)));
  var invalid=original.ToArray();invalid[^1]=float.NaN;
  Assert.Throws<InvalidDataException>(()=>transform.Convert(invalid));
 }

 [TestMethod]
 public async Task BayerWideDecodeMatchesSeparateNativeAndIccStagesOnAuthorizedInput()
 {
  var path=Environment.GetEnvironmentVariable("KITAO_RC7_GRAPH_PHOTO");
  if(string.IsNullOrEmpty(path)){Assert.Inconclusive("Explicit authorized Bayer ARW required");return;}
  var definition=Definition() with{WhiteBalance="CameraGains",RedGain=1.03};
  var decoder=new RAWSelectionAssistant.Core.Services.RawToJpeg.ProfessionalRawDecoder();
  var separate=await decoder.DecodeAsync(path,RawWideOutputV1.BaseDefinition(definition));
  using var source=separate.Image;
  var reference=RawWideOutputV1.ConvertMaster(separate,definition);using var old=reference.Image;
  var expected=System.Security.Cryptography.SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(old.Rgb32.Span));
  var orientation=old.Orientation;old.Dispose();source.Dispose();
  var actual=await decoder.DecodeAsync(path,definition);using var image=actual.Image;
  ProfessionalRawPipeline.ValidateMaster(actual,definition);
  CollectionAssert.AreEqual(expected,System.Security.Cryptography.SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(image.Rgb32.Span)));
  Assert.AreEqual(orientation,image.Orientation);
  Assert.AreEqual(JsonSerializer.Serialize(reference.Contract),JsonSerializer.Serialize(actual.Contract));
 }
}
