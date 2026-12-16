using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;

internal static class Program
{
    const string ExpectedRaw="5f1f9b5b7899d983042ca038e7718b4ef6bb9d0f54ce05c15b66bf86316c02dd";
    [DllImport("user32")]static extern nint GetThreadDesktop(uint thread);
    [DllImport("kernel32")]static extern uint GetCurrentThreadId();
    [DllImport("user32",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformation(nint handle,int index,StringBuilder buffer,int length,out int used);
    [DllImport("user32",EntryPoint="GetUserObjectInformationW",ExactSpelling=true)]static extern bool DesktopFlag(nint handle,int index,out int flag,int length,out int used);
    static void Check(bool condition,string message){if(!condition)throw new InvalidDataException(message);}
    static string Hash(string file){using var stream=File.OpenRead(file);return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();}
    static string Pixels(BitmapSource image){var rgb=new FormatConvertedBitmap(image,PixelFormats.Rgb24,null,0);var bytes=new byte[rgb.PixelWidth*rgb.PixelHeight*3];rgb.CopyPixels(bytes,rgb.PixelWidth*3,0);return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();}
    static string Recipe(ReferenceColorWorkspaceViewModel vm)=>JsonSerializer.Serialize(vm.ActiveTarget!.RawDefinition);
    static string Stack(ReferenceColorWorkspaceViewModel vm)=>JsonSerializer.Serialize(vm.Editor.AdjustmentStack);
    static async Task Settle(ReferenceColorWorkspaceViewModel vm)
    {
        var deadline=DateTime.UtcNow.AddSeconds(35);
        do{await Task.Delay(50);await vm.RawLocalPreviewWork;}
        while((!vm.Editor.IsSettled||vm.IsLoading)&&DateTime.UtcNow<deadline);
        Check(vm.Editor.IsSettled&&!vm.IsLoading,"Preview did not settle");
        var work=(Task)typeof(ReferenceColorWorkspaceViewModel).GetProperty("LayerThumbnailWork",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(vm)!;
        await work;await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }
    [STAThread]static int Main(string[] args)
    {
        if(args.Length!=3)return 2;var phase=args[0];var root=Path.GetFullPath(args[1]);var product=Path.GetFullPath(args[2]);
        var app=new RAWSelectionAssistant.App();app.InitializeComponent();app.Startup+=(_,_)=>{};app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        int result=1;
        app.Dispatcher.BeginInvoke(new Action(async()=>
        {
            try{await Run(phase,root,product);result=0;}
            catch(Exception error){File.WriteAllText(Path.Combine(root,phase+"-failure.private.txt"),error.ToString());}
            finally{app.Shutdown(result);}
        }));
        app.Run();return result;
    }
    static async Task Run(string phase,string root,string product)
    {
        var desktop=GetThreadDesktop(GetCurrentThreadId());var name=new StringBuilder(256);
        Check(GetUserObjectInformation(desktop,2,name,512,out _)&&name.ToString()==Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")&&name.ToString().StartsWith("KitaoQA_")&&DesktopFlag(desktop,6,out var input,4,out _)&&input==0,"Owned non-input desktop required");
        Check(Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME")=="1"&&Path.GetFullPath(Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT")??"")==Path.GetFullPath(Path.Combine(root,phase+"-runtime")),"Explicit independent runtime required");
        var source=Path.Combine(root,"a550.ARW");Check(Hash(source)==ExpectedRaw,"Authorized source changed");
        var package=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"binding.private.json"))).RootElement;
        var bindings=new Dictionary<string,string>();
        foreach(var assembly in new[]{typeof(ReferenceColorWorkspaceViewModel).Assembly,typeof(ProfessionalRawDefinition).Assembly,typeof(PixelTart.Modules.AssetLibrary.AssetLibraryPage).Assembly})
        {
            var file=assembly.Location;var filename=Path.GetFileName(file);var sha=Hash(file);
            Check(sha==package.GetProperty("binarySha256").GetProperty(filename).GetString(),"Published assembly differs");bindings[filename]=sha;
        }
        using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs());
        var session=Path.Combine(root,"masked.ptstudio.json");
        if(phase=="write")
        {
            Check(await vm.LoadTargetAsync(source),vm.StatusText);Check(!vm.CanEditSceneExposure,"Ordinary package must keep diagnostic SceneExposure disabled");
            Check(await vm.CreateLinearGraphVariantAsync(LinearGraphV8.SRgb),vm.StatusText);await Settle(vm);
            var parameter=ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.BasicTone).Single(p=>p.Key=="exposure");
            var baseline=Pixels(vm.Editor.MatchedImage!);vm.Editor.SetToolParameter(parameter,.7);await Settle(vm);var allImage=Pixels(vm.Editor.MatchedImage!);Check(baseline!=allImage,"Exposure did not change actual pixels");
            Check(vm.Editor.LocalCompositeEditingAvailable&&vm.Editor.SelectedNodeEditable,"Formal RAW node brush unavailable");
            vm.Editor.AddMaskStroke(new([new(.25,.5),new(.35,.52)],.15,.5,.8,1));await Settle(vm);
            var node=vm.Editor.SelectedAdjustmentNode!;var nodeId=node.Id;Check(node.LocalMask?.Strokes.Count==1,"Brush stroke not stored");
            var masked=Pixels(vm.Editor.MatchedImage!);Check(masked!=allImage&&masked!=baseline,"Mask did not affect actual exposure pixels");
            var beforeLock=Stack(vm);vm.Editor.SelectedNodeLocked=true;var locked=Stack(vm);
            vm.Editor.SetToolParameter(parameter,2);vm.Editor.AddMaskStroke(new([new(.7,.5)],.15,.5,.8,1));Check(locked==Stack(vm),"Locked node changed");
            vm.Editor.SelectedNodeLocked=false;Check(Stack(vm)==beforeLock,"Unlock changed other recipe fields");
            vm.Editor.InvertLocalMask();await Settle(vm);Check(Stack(vm)!=beforeLock,"Invert did not change mask");
            await vm.PhotoGradeUndoCommand.ExecuteAsync(null);await Settle(vm);Check(Stack(vm)==beforeLock,"Undo did not restore mask");Check(Pixels(vm.Editor.MatchedImage!)==masked,"Undo pixels differ");
            await vm.PhotoGradeRedoCommand.ExecuteAsync(null);await Settle(vm);Check(vm.Editor.SelectedAdjustmentNode!.LocalMask!.Inverted,"Redo did not restore inversion");
            await vm.PhotoGradeUndoCommand.ExecuteAsync(null);await Settle(vm);Check(Stack(vm)==beforeLock,"Second undo changed recipe");
            Check(vm.LayerThumbnailContext is{} context&&context.Outputs.ContainsKey(nodeId)&&context.Masks.ContainsKey(nodeId),"Actual node output/mask thumbnails missing");
            var maskPreview=vm.LayerThumbnailContext!.Masks[nodeId];Check(Math.Abs((double)maskPreview.PixelWidth/maskPreview.PixelHeight-1.5)<.05,"Mask thumbnail lost source aspect");
            var version=vm.ActiveTarget!.ActiveEditVersionId!.Value;var definition=Recipe(vm);
            await vm.CreateR53VariantAsync(false);Check(vm.ActiveTarget.ActiveEditVersionId!=version,"Variant identity not changed");
            vm.Editor.SetToolParameter(parameter,-.4);await Settle(vm);await vm.SwitchEditVersionAsync(version);await Settle(vm);
            Check(Recipe(vm)==definition&&Pixels(vm.Editor.MatchedImage!)==masked,"Original variant recipe/pixels not restored");
            await vm.SaveSessionAsync(session);
            var page=new PhotoGradePageView{DataContext=vm};var window=new Window{Content=page,Width=1600,Height=950,ShowInTaskbar=false,ShowActivated=false};window.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);window.UpdateLayout();
            var screenshot=new RenderTargetBitmap(1600,950,96,96,PixelFormats.Pbgra32);screenshot.Render(page);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(screenshot));using(var output=File.Create(Path.Combine(root,"raw-mask.png")))png.Save(output);
            window.Close();page.DataContext=null;
            var export=Path.Combine(root,"first.tif");
            var inspection=await ProfessionalRawExport.WriteAsync(vm.ActiveTarget.LinearRawMaster!,vm.ActiveTarget.RawDefinition!,export,StudioExportFormat.Tiff);
            var checkedOutput=ProfessionalRawExport.Inspect(export,vm.ActiveTarget.LinearRawMaster!,vm.ActiveTarget.RawDefinition!,StudioExportFormat.Tiff);
            Check(checkedOutput.Width==4608&&checkedOutput.Height==3072&&checkedOutput.BitDepth==16&&checkedOutput.MaximumError==0,"Full precision TIFF16 validation failed");
            File.WriteAllText(Path.Combine(root,"expected.private.json"),JsonSerializer.Serialize(new{definition,stack=Stack(vm),preview=masked,version,nodeId,output=Hash(export),width=checkedOutput.Width,height=checkedOutput.Height}));
            File.WriteAllText(Path.Combine(root,"write.json"),JsonSerializer.Serialize(new{status="PASS",sourceHash=Hash(source),bindings,pid=Environment.ProcessId,ordinaryRelease=true,diagnosticSceneDisabled=true,processingVersion=8,workingSpace=LinearGraphV8.SRgb,exposure=.7,brushStrokes=1,actualPixelsChanged=true,nodeLocked=true,undoRedo=true,variantRestored=true,nodeAndMaskThumbnails=true,saved=true,fullOutput=checkedOutput,outputSha256=Hash(export),privatePeakBytes=Process.GetCurrentProcess().PrivateMemorySize64,workingSetPeakBytes=Process.GetCurrentProcess().PeakWorkingSet64},new JsonSerializerOptions{WriteIndented=true}));
        }
        else
        {
            Check(phase=="reopen","Unknown phase");var expected=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"expected.private.json"))).RootElement;
            await vm.LoadSessionAsync(session);await Settle(vm);
            Check(Recipe(vm)==expected.GetProperty("definition").GetString()&&Stack(vm)==expected.GetProperty("stack").GetString(),"Reopened recipe differs");
            Check(vm.ActiveTarget!.ActiveEditVersionId==expected.GetProperty("version").GetGuid(),"Reopened variant differs");
            Check(Pixels(vm.Editor.MatchedImage!)==expected.GetProperty("preview").GetString(),"Reopened preview pixels differ");
            var export=Path.Combine(root,"reopened.tif");await ProfessionalRawExport.WriteAsync(vm.ActiveTarget.LinearRawMaster!,vm.ActiveTarget.RawDefinition!,export,StudioExportFormat.Tiff);
            var inspection=ProfessionalRawExport.Inspect(export,vm.ActiveTarget.LinearRawMaster!,vm.ActiveTarget.RawDefinition!,StudioExportFormat.Tiff);
            Check(Hash(export)==expected.GetProperty("output").GetString(),"Independent reopen full TIFF bytes differ");
            Check(Hash(source)==ExpectedRaw,"Source changed after reopen/export");
            File.WriteAllText(Path.Combine(root,"reopen.json"),JsonSerializer.Serialize(new{status="PASS",sourceHash=Hash(source),bindings,pid=Environment.ProcessId,recipeExact=true,variantExact=true,previewPixelsExact=true,fullTiffBytesExact=true,inspection,outputSha256=Hash(export)},new JsonSerializerOptions{WriteIndented=true}));
        }
        Check(Hash(source)==ExpectedRaw,"Original source was changed");
    }
    sealed class Dialogs:IDialogService
    {
        public IReadOnlyList<string> ChooseFiles(string t,string f,bool m)=>[];public string? ChooseFolder(string t,string? initialDirectory=null)=>null;public string? ChooseSaveFile(string t,string f,string e,string? suggestedFileName=null)=>null;public bool Confirm(string m,string t)=>false;public void ShowInfo(string m){}public void ShowError(string m){}public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> ids)=>ids;public HelpAction ShowHelp()=>HelpAction.None;public void ShowFeedback(){}public RawFileEntry? ChooseRawCandidate(IReadOnlyList<RawFileEntry> c)=>null;public bool ShowMediaDetails(MediaSelectionItem i,bool b)=>false;public void RevealFile(string p){}
    }
}
