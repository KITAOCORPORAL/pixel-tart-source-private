using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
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
[TestClass,DoNotParallelize]
public sealed class Rc83NodeInspectionTests
{
    static byte[] Rgb(BitmapSource image){var b=new FormatConvertedBitmap(image,PixelFormats.Rgb24,null,0);var bytes=new byte[b.PixelWidth*b.PixelHeight*3];b.CopyPixels(bytes,b.PixelWidth*3,0);return bytes;}
    static async Task WaitSettled(ReferenceColorWorkspaceViewModel vm){await vm.RawLocalPreviewWork;var until=DateTime.UtcNow.AddSeconds(15);while(!vm.Editor.IsSettled&&DateTime.UtcNow<until)await Task.Delay(20);Assert.IsTrue(vm.Editor.IsSettled);await vm.LayerThumbnailWork;}
    static async Task<string> Input(string root){var file=Path.Combine(root,"synthetic.tif");using var cms=new LcmsRgbEngine();using var pixels=new HighBitDepthImageBuffer(640,480,Enumerable.Range(0,640*480*3).Select(i=>.08f+(i%300)*.001f).ToArray());await AtomicTiffWriter.WriteRgb48Async(file,pixels,new(IccProfile:cms.StandardProfile("sRGB").Bytes()));return file;}
    static async Task Setup(ReferenceColorWorkspaceViewModel vm,string file){Assert.IsTrue(await vm.LoadTargetAsync(file),vm.StatusText);Assert.IsTrue(await vm.CreateLinearGraphVariantAsync(LinearGraphV8.Romm),vm.StatusText);var p=ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.BasicTone).Single(x=>x.Key=="exposure");vm.Editor.SetToolParameter(p,.4);await WaitSettled(vm);}
    [TestMethod]public Task NodeProxyAndNativeRegionUseFrozenRouteAndNeverChangeEditorOrExport()=>RunSta(async()=>
    {
        EnsureTestApplication();var root=Directory.CreateTempSubdirectory("rc83-node-");try{
        using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());var file=await Input(root.FullName);await Setup(vm,file);
        var id=vm.Editor.AdjustmentNodes[0].Id;var recipe=JsonSerializer.Serialize(vm.ActiveTarget!.RawDefinition);var final=Rgb(vm.Editor.MatchedImage!);var sourceHash=Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(file)));
        using var inspection=vm.InspectNode(id);Assert.IsNotNull(inspection);var preview=await inspection.RenderAsync(1600,null,default);Assert.AreEqual(640,preview.PixelWidth);
        var region=new Rect(13,17,101,83);var actual=await inspection.RenderAsync(0,region,default);
        using var expected=DocumentWorkingRendererV2.Region(vm.ActiveTarget.LinearRawMaster!,vm.ActiveTarget.RawDefinition!,13,17,101,83,default);using var cms=new LcmsRgbEngine();using var transform=cms.CreateTransform(vm.ActiveTarget.RawDefinition!.ColorState!.Working,cms.StandardProfile("sRGB"));using var displayed=new HighBitDepthImageBuffer(101,83,transform.Convert(expected.Rgb32.Span));CollectionAssert.AreEqual(displayed.ToVisualRgb24().Rgb24.ToArray(),Rgb(actual));
        Assert.AreEqual(recipe,JsonSerializer.Serialize(vm.ActiveTarget.RawDefinition));CollectionAssert.AreEqual(final,Rgb(vm.Editor.MatchedImage!));Assert.AreEqual(sourceHash,Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(file))));
        var output=Path.Combine(root.FullName,"exact.tif");await ProfessionalRawExport.WriteAsync(vm.ActiveTarget.LinearRawMaster!,vm.ActiveTarget.RawDefinition!,output,StudioExportFormat.Tiff,default);Assert.AreEqual(640,DocumentColorWorkflowV1.Inspect(output,vm.ActiveTarget.LinearRawMaster!,vm.ActiveTarget.RawDefinition!,StudioExportFormat.Tiff).Width);
        var save=Path.Combine(root.FullName,"node.ptstudio.json");await vm.SaveSessionAsync(save);using var reopened=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());await reopened.LoadSessionAsync(save);Assert.AreEqual(recipe,JsonSerializer.Serialize(reopened.ActiveTarget!.RawDefinition));
        }finally{root.Delete(true);}
    });
    [TestMethod]public Task PKeyViewRefinesWithoutMutatingFinalAndEscCancelsLateTiles()=>RunSta(async()=>
    {
        EnsureTestApplication();var root=Directory.CreateTempSubdirectory("rc83-node-ui-");try{
        using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());await Setup(vm,await Input(root.FullName));vm.R53Professional=true;
        var page=new PhotoGradePageView{DataContext=vm};page.Measure(new Size(1400,900));page.Arrange(new Rect(0,0,1400,900));page.UpdateLayout();await vm.LayerThumbnailWork;
        var recipe=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);var final=Rgb(vm.Editor.MatchedImage!);var id=vm.Editor.AdjustmentNodes[0].Id;
        Assert.IsTrue(page.ShowR54NodePreview(id));await page.R54NodePreviewWork;Assert.AreEqual(id,page.R54PreviewNodeId);Assert.AreEqual(640,page.R54NodeViewport!.Matched!.PixelWidth);
        var main=(ColorStudioImageViewport)page.FindName("PhotoViewport");main.State.SetZoom(2);page.RequestR54NodeDetail();await page.R54NodeDetailWork;Assert.IsNotNull(page.R54NodeViewport.Tiles);Assert.IsGreaterThan(0,page.R54NodeViewport.Tiles.Count);Assert.AreEqual(main.State.Zoom,page.R54NodeViewport.State.Zoom);
        var prior=page.R54NodeDetailWork;page.ClearR54NodePreview();await prior;Assert.IsNull(page.R54PreviewNodeId);Assert.IsNull(page.R54NodeViewport.Matched);Assert.IsNull(page.R54NodeViewport.Tiles);
        Assert.AreEqual(recipe,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));CollectionAssert.AreEqual(final,Rgb(vm.Editor.MatchedImage!));
        Assert.IsTrue(page.ShowR54NodePreview(id));vm.Editor.SelectedAdjustmentNode=vm.Editor.AdjustmentNodes[0] with{Name="changed"};page.ClearR54NodePreview();await page.R54NodePreviewWork;Assert.IsNull(page.R54NodeViewport.Matched);page.DataContext=null;
        }finally{root.Delete(true);}
    });
    [TestMethod]public Task RetiredOrCancelledInspectionCannotReturnNewWorkAndDisconnectedNodeIsRejected()=>RunSta(async()=>
    {
        EnsureTestApplication();var root=Directory.CreateTempSubdirectory("rc83-node-cancel-");try{
        using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());await Setup(vm,await Input(root.FullName));Assert.IsNull(vm.InspectNode(Guid.NewGuid()));var view=vm.InspectNode(vm.Editor.AdjustmentNodes[0].Id)!;
        using var stop=new CancellationTokenSource();stop.Cancel();await Assert.ThrowsAsync<OperationCanceledException>(()=>view.RenderAsync(1600,null,stop.Token));view.Dispose();await Assert.ThrowsAsync<OperationCanceledException>(()=>view.RenderAsync(1600,null,default));
        }finally{root.Delete(true);}
    });
    [TestMethod]public Task RoutedMixAndSerialGroupInspectionMatchExistingRendererAndIgnoreDownstream()=>RunSta(async()=>
    {
        EnsureTestApplication();var root=Directory.CreateTempSubdirectory("rc83-node-route-");try{
        using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());await Setup(vm,await Input(root.FullName));
        vm.Editor.AddGraphSerialNode("BasicTone");var p=ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.BasicTone).Single(x=>x.Key=="exposure");vm.Editor.SetToolParameter(p,.8);await WaitSettled(vm);
        var serial=vm.Editor.AdjustmentStack;vm.Editor.ApplyTargetSnapshot(null,null,serial with{Graph=StudioNodeGraph.FromSerial(serial.Nodes) with{GroupAmount=.5}},render:false);await WaitSettled(vm);Assert.AreEqual(.5,vm.Editor.ProfessionalGroupAmount);var first=vm.Editor.AdjustmentNodes[0];using(var inspect=vm.InspectNode(first.Id)!)
        {var got=await inspect.RenderAsync(1600,null,default);var stack=vm.Editor.AdjustmentStack;var expectedStack=stack with{Nodes=[first],Graph=StudioNodeGraph.FromSerial([first]) with{GroupAmount=.5}};using var expected=DocumentWorkingRendererV2.Preview(vm.ActiveTarget!.LinearRawMaster!,vm.ActiveTarget.RawDefinition! with{LocalEdits=new(expectedStack,2)},1600,default);CollectionAssert.AreEqual(expected.ToVisualRgb24().Rgb24.ToArray(),Rgb(got));}
        Assert.IsTrue(vm.Editor.AddParallelGraphBranch());await WaitSettled(vm);var mix=vm.Editor.AdjustmentNodes.Last(n=>n.Type==ColorStudioNodeType.GraphMix);using var mixed=vm.InspectNode(mix.Id);Assert.IsNotNull(mixed);var region=new Rect(0,0,80,60);var pixels=await mixed.RenderAsync(0,region,default);var again=await mixed.RenderAsync(0,region,default);Assert.AreSame(pixels,again,"Identical region must reuse the bounded node tile cache.");
        var before=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);vm.Editor.ProfessionalGroupEnabled=false;Assert.IsFalse(mixed.IsCurrent);Assert.AreEqual(before,JsonSerializer.Serialize(vm.Editor.AdjustmentStack with{Graph=vm.Editor.AdjustmentStack.Graph! with{GroupEnabled=true}}));
        }finally{root.Delete(true);}
    });
    [TestMethod]public Task DisplayManagedInspectionUsesConvertedSingleRegionAndDetachClearsIt()=>RunSta(async()=>
    {
        EnsureTestApplication();var root=Directory.CreateTempSubdirectory("rc83-node-icc-");try{
        using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());await Setup(vm,await Input(root.FullName));vm.R53Professional=true;
        var page=new PhotoGradePageView{DataContext=vm};page.Measure(new Size(1400,900));page.Arrange(new Rect(0,0,1400,900));page.UpdateLayout();await vm.LayerThumbnailWork;
        var main=(ColorStudioImageViewport)page.FindName("PhotoViewport");using var cms=new LcmsRgbEngine();main.ManualDisplayProfile=cms.StandardProfile("sRGB");main.DisplayColorEnabled=true;
        var stack=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);Assert.IsTrue(page.ShowR54NodePreview(vm.Editor.AdjustmentNodes[0].Id));await page.R54NodePreviewWork;main.State.SetZoom(2);page.RequestR54NodeDetail();await page.R54NodeDetailWork;
        var node=page.R54NodeViewport!;Assert.IsTrue(node.DisplayColorEnabled);Assert.IsNull(node.Tiles);Assert.IsNotNull(node.DetailMatched);Assert.IsFalse(node.DetailRegion.IsEmpty);await node.DisplayColorWork;
        Assert.AreNotSame(node.DetailMatched,node.PresentedDisplayPixels(node.DetailMatched));Assert.AreEqual(stack,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));
        page.DataContext=null;Assert.IsNull(page.R54PreviewNodeId);Assert.IsNull(node.Matched);Assert.IsNull(node.DetailMatched);Assert.IsFalse(node.DisplayColorEnabled);
        }finally{root.Delete(true);}
    });
    [TestMethod]public Task RawDefinitionChangeInvalidatesInspectionWithoutChangingNodeStack()=>RunSta(async()=>
    {
        EnsureTestApplication();var root=Directory.CreateTempSubdirectory("rc83-node-stale-");try{
        using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());await Setup(vm,await Input(root.FullName));var stack=vm.Editor.AdjustmentStack;
        using var node=vm.InspectNode(stack.Nodes[0].Id)!;vm.ActiveTarget!.RawDefinition=vm.ActiveTarget.RawDefinition! with{SceneExposure=new SceneExposureV1(.7)};
        Assert.AreSame(stack,vm.Editor.AdjustmentStack);Assert.IsFalse(node.IsCurrent);await Assert.ThrowsAsync<OperationCanceledException>(()=>node.RenderAsync(1600,null,default));
        }finally{root.Delete(true);}
    });
    [TestMethod]public Task CompactScopeRailAndUnsupportedRawPresetsExplainStateWithoutBlankCards()=>RunSta(async()=>
    {
        EnsureTestApplication();var root=Directory.CreateTempSubdirectory("rc83-rail-");try{
        using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());await Setup(vm,await Input(root.FullName));vm.R53Professional=true;
        var page=new PhotoGradePageView{DataContext=vm};page.Measure(new Size(1400,900));page.Arrange(new Rect(0,0,1400,900));page.UpdateLayout();await vm.LayerThumbnailWork;
        var rail=(System.Windows.Controls.Button)page.FindName("R54ScopesRail");Assert.IsGreaterThanOrEqualTo(44d,rail.ActualHeight,"Two Chinese scope characters require more than inherited 24 DIP button height.");
        var cards=(System.Windows.Controls.StackPanel)page.FindName("R53ResourceContent");var grid=cards.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().Single();Assert.IsGreaterThanOrEqualTo(4,grid.Children.Count);
        foreach(var cell in grid.Children.OfType<System.Windows.Controls.StackPanel>()){var choose=cell.Children.OfType<System.Windows.Controls.Button>().First();Assert.IsFalse(choose.IsEnabled);var content=(System.Windows.Controls.StackPanel)choose.Content;Assert.IsFalse(content.Children.OfType<System.Windows.Controls.Image>().Any());Assert.IsTrue(content.Children.OfType<System.Windows.Controls.TextBlock>().Any(x=>x.Text=="使用右侧调色工具"));}
        var recipe=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);rail.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));page.UpdateLayout();Assert.AreEqual(Visibility.Collapsed,rail.Visibility);Assert.AreEqual(recipe,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));page.DataContext=null;
        }finally{root.Delete(true);}
    });
    [TestMethod]public Task AuthorizedRawNodeInspectionRetainsSourceAndShowsNativeViewport()=>Rc82RawProcessFixture.Run<Rc83NodeInspectionTests>(nameof(AuthorizedRawNodeInspectionRetainsSourceAndShowsNativeViewport),()=>RunSta(async()=>
    {
        var sample=Environment.GetEnvironmentVariable("KITAO_RC83_NODE_RAW");var output=Environment.GetEnvironmentVariable("KITAO_RC83_NODE_OUTPUT");if(string.IsNullOrEmpty(sample)||string.IsNullOrEmpty(output)){Assert.Inconclusive("Explicit authorized isolated RAW and output required.");return;}
        EnsureTestApplication();Directory.CreateDirectory(output);var source=Path.Combine(output,"sample.ARW");File.Copy(sample,source,false);var hash=Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(source)));
        using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());await Setup(vm,source);vm.R53Professional=true;var page=new PhotoGradePageView{DataContext=vm};page.Measure(new Size(1400,900));page.Arrange(new Rect(0,0,1400,900));page.UpdateLayout();await vm.LayerThumbnailWork;
        var recipe=JsonSerializer.Serialize(vm.ActiveTarget!.RawDefinition);Assert.IsTrue(page.ShowR54NodePreview(vm.Editor.AdjustmentNodes[0].Id));await page.R54NodePreviewWork;var viewport=(ColorStudioImageViewport)page.FindName("PhotoViewport");viewport.State.SetZoom(1);page.RequestR54NodeDetail();await page.R54NodeDetailWork;Assert.IsNotNull(page.R54NodeViewport!.Tiles);Assert.IsGreaterThan(0,page.R54NodeViewport.Tiles.Count);Assert.IsTrue(page.R54NodeViewport.Tiles.All(t=>t.After.PixelWidth==t.Region.Width&&t.After.PixelHeight==t.Region.Height));
        page.UpdateLayout();var image=new RenderTargetBitmap(1400,900,96,96,PixelFormats.Pbgra32);image.Render(page);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));using(var stream=File.Create(Path.Combine(output,"node-native-OFFSCREEN.png")))png.Save(stream);
        Assert.AreEqual(recipe,JsonSerializer.Serialize(vm.ActiveTarget.RawDefinition));Assert.AreEqual(hash,Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(source))));var tiles=page.R54NodeViewport.Tiles.Count;page.ClearR54NodePreview();await page.R54NodePreviewWork;await page.R54NodeDetailWork;page.DataContext=null;
        await File.WriteAllTextAsync(Path.Combine(output,"receipt.json"),JsonSerializer.Serialize(new{sourceSha256=hash,temporaryNodeReadOnly=true,nativeTiles=tiles,recipeUnchanged=true,sourceUnchanged=true,scope="Actual authorized RAW through original PV8 renderer in WPF test page; offscreen native control, not physical display or new release EXE"}));
    }));}
