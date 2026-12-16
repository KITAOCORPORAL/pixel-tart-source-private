using System.IO;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;
using RAWSelectionAssistant.Core.Services.Export;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass, DoNotParallelize]
public sealed class Rc82CmsTests
{
    [TestMethod]
    public Task ChangedSourceOrUnapprovedAssignmentCannotCreateAColorSibling() => RunSta(async () =>
    {
        EnsureTestApplication();
        var root=Directory.CreateTempSubdirectory("rc82-rgb-");
        var file=Path.Combine(root.FullName,"source.png");
        WritePng(file,255);
        var original=SHA256.HashData(File.ReadAllBytes(file));
        using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
        Assert.IsTrue(await vm.LoadTargetAsync(file));
        var target=vm.ActiveTarget!;
        var id=target.ActiveEditVersionId;
        var count=target.EditVersions.Count;
        await vm.CreateManagedColorVariantAsync(); // Dialog declines the untagged interpretation.
        Assert.HasCount(count,target.EditVersions);
        Assert.AreEqual(id,target.ActiveEditVersionId);
        CollectionAssert.AreEqual(original,SHA256.HashData(File.ReadAllBytes(file)));
        WritePng(file,128);
        await vm.CreateManagedColorVariantAsync(assign:true);
        Assert.AreEqual(id,target.ActiveEditVersionId);
        Assert.HasCount(count,target.EditVersions);
        Assert.IsNull(target.RawDefinition);
        StringAssert.Contains(vm.StatusText,"变化");
        Assert.IsFalse(vm.IsInstantGenerating);
    });

    [TestMethod]
    public Task ExplicitPhotoVariantRejectsAlphaAndRetainsSource() => RunSta(async () =>
    {
        EnsureTestApplication();
        var root=Directory.CreateTempSubdirectory("rc82-alpha-");
        var file=Path.Combine(root.FullName,"alpha.png");
        WritePng(file,122);
        var original=File.ReadAllBytes(file);
        using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
        Assert.IsTrue(await vm.LoadTargetAsync(file));
        var count=vm.ActiveTarget!.EditVersions.Count;
        await vm.CreateManagedColorVariantAsync(assign:true);
        Assert.HasCount(count,vm.ActiveTarget.EditVersions);
        StringAssert.Contains(vm.StatusText,"不透明");
        Assert.IsNull(vm.ActiveTarget.RawDefinition);
        CollectionAssert.AreEqual(original,File.ReadAllBytes(file));
    });

    [TestMethod]
    public Task PendingProfileImportCannotPublishToAnotherPhotoOrAlterPv8() => RunSta(async () =>
    {
        EnsureTestApplication();
        var root=Directory.CreateTempSubdirectory("rc82-stale-");
        var a=Path.Combine(root.FullName,"before.tif");
        var b=Path.Combine(root.FullName,"after.tif");
        using var cms=new LcmsRgbEngine();
        using var pixels=new HighBitDepthImageBuffer(320,200,Enumerable.Repeat(.25f,320*200*3).ToArray());
        await AtomicTiffWriter.WriteRgb48Async(a,pixels,new(IccProfile:cms.StandardProfile("DisplayP3").Bytes()));
        await AtomicTiffWriter.WriteRgb48Async(b,pixels,new(IccProfile:cms.StandardProfile("AdobeRGB").Bytes()));
        using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
        Assert.IsTrue(await vm.LoadTargetAsync(a));
        var target=vm.ActiveTarget!;
        var count=target.EditVersions.Count;
        var pending=vm.CreateManagedColorVariantAsync();
        Assert.IsTrue(await vm.LoadTargetAsync(b));
        await pending;
        Assert.AreEqual(b,vm.ActiveTarget!.Path);
        Assert.HasCount(count,target.EditVersions);
        Assert.IsNull(target.RawDefinition);
        Assert.IsNull(vm.ActiveTarget.RawDefinition);
        Assert.IsTrue(await vm.CreateLinearGraphVariantAsync(LinearGraphV8.Ap1),vm.StatusText);
        var pv8=vm.ActiveTarget.RawDefinition;
        CollectionAssert.DoesNotContain(vm.Editor.LayerBlendModes.ToArray(),StudioLayerBlend.Overlay);
        await vm.CreateManagedColorVariantAsync(assign:true);
        Assert.AreSame(pv8,vm.ActiveTarget.RawDefinition);
        Assert.AreEqual(cms.StandardProfile("AdobeRGB").Sha256,pv8!.ColorState!.Input.Sha256);
    });

    private static void WritePng(string path,byte alpha)
    {
        var encoder=new PngBitmapEncoder();
        var values=Enumerable.Repeat(new byte[]{32,68,124,alpha},32*16).SelectMany(p=>p).ToArray();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(32,16,96,96,PixelFormats.Bgra32,null,values,128)));
        using var file=File.Create(path);
        encoder.Save(file);
    }
}
