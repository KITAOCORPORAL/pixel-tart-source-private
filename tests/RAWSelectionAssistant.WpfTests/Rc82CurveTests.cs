using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;
using RAWSelectionAssistant.Core.Services.Export;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass, DoNotParallelize]
public sealed class Rc82CurveTests
{
    [TestMethod]
    public Task CurveOnParallelBranchReopensAndMatchesIccTiff16() => RunSta(async () =>
    {
        EnsureTestApplication();
        var root=Directory.CreateTempSubdirectory("rc82-curves-");
        var file=Path.Combine(root.FullName,"source.tif");
        var doc=Path.Combine(root.FullName,"curves.ptstudio.json");
        var output=Path.Combine(root.FullName,"output.tif");
        using var cms=new LcmsRgbEngine();
        var p3=cms.StandardProfile("DisplayP3");
        using var pixels=new HighBitDepthImageBuffer(100,72,Enumerable.Range(0,100*72*3).Select(i=>(i%234+10)/255f).ToArray());
        await AtomicTiffWriter.WriteRgb48Async(file,pixels,new(IccProfile:p3.Bytes()));
        var hash=SHA256.HashData(File.ReadAllBytes(file));
        string recipe;
        float[] frozen;
        using(var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs()))
        {
            Assert.IsTrue(await vm.LoadTargetAsync(file));
            vm.ManagedOutputSpace="DisplayP3";
            Assert.IsTrue(await vm.CreateLinearGraphVariantAsync(LinearGraphV8.Ap1),vm.StatusText);
            var editor=vm.Editor;
            Assert.IsTrue(editor.AddParallelGraphBranch(),editor.StatusText);
            Assert.IsTrue(editor.AddGraphSerialNode("Curve"),editor.StatusText);
            var id=editor.SelectedAdjustmentNode!.Id;
            var view=new StudioCurveEditor {DataContext=vm,Compact=true};
            var win=new Window{Content=view,ShowActivated=false,ShowInTaskbar=false,Width=340,Height=350};
            try
            {
                win.Show();win.UpdateLayout();
                var channels=(StackPanel)view.Children[1];
                var luma=channels.Children.OfType<Button>().Single(x=>x.Tag as string=="y");
                Assert.IsTrue(luma.IsVisible);
                var before=JsonSerializer.Serialize(editor.AdjustmentStack);
                luma.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.AreEqual(before,JsonSerializer.Serialize(editor.AdjustmentStack));
                editor.SetCurvePoints("rgb",[new(0,0),new(.25,.28),new(.5,.46),new(1,.84)]);
                editor.SetCurvePoints("r",[new(0,0),new(.4,.42),new(1,1)]);
                editor.SetCurvePoints("y",[new(0,0),new(.25,.26),new(.5,.52),new(1,.92)]);
                await vm.RawLocalPreviewWork;
                Assert.AreEqual(id,editor.SelectedAdjustmentNode!.Id);
                Assert.AreEqual(4,editor.SelectedAdjustmentNode.NumericParameters["y_count"]);
                Assert.AreEqual(8,editor.AdjustmentStack.ProcessingVersion);
                Assert.HasCount(1,editor.AdjustmentNodes.Where(n=>n.Type==ColorStudioNodeType.GraphMix));
                var current=vm.ActiveTarget!;
                var definition=current.RawDefinition!;
                using var result=DocumentColorWorkflowV1.RenderResult(current.LinearRawMaster!,definition,id);
                frozen=result.Pixels.Rgb32.ToArray();
                Assert.IsFalse(frozen.AsSpan().SequenceEqual(current.LinearRawMaster!.Image.Rgb32.Span));
                recipe=JsonSerializer.Serialize(definition);
                await vm.SaveSessionAsync(doc);
            }
            finally {win.Close();}
        }
        using var reopened=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
        await reopened.LoadSessionAsync(doc);
        var target=reopened.ActiveTarget!;
        Assert.AreEqual(recipe,JsonSerializer.Serialize(target.RawDefinition));
        using var replay=DocumentColorWorkflowV1.RenderResult(target.LinearRawMaster!,target.RawDefinition!,target.ActiveEditVersionId);
        CollectionAssert.AreEqual(frozen,replay.Pixels.Rgb32.ToArray());
        var proof=await DocumentColorWorkflowV1.WriteAsync(target.LinearRawMaster!,target.RawDefinition!,output,StudioExportFormat.Tiff,default);
        Assert.AreEqual(16,proof.BitDepth);
        Assert.AreEqual(p3.Sha256,DocumentColorWorkflowV1.InspectInput(output,cms).Profile.Sha256);
        using var convert=cms.CreateTransform(target.RawDefinition!.ColorState!.Working,p3);
        var expected=convert.Convert(frozen);
        using var check=File.OpenRead(output);
        var decoded=TiffReadBack.Read(check).Rgb48Samples.ToArray();
        Assert.HasCount(expected.Length,decoded);
        for(int i=0;i<expected.Length;i++)Assert.AreEqual(Math.Clamp(Math.Round(expected[i]*65535),0,65535),decoded[i],1d);
        CollectionAssert.AreEqual(hash,SHA256.HashData(File.ReadAllBytes(file)));
    });
}
