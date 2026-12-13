using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;

internal static class Program
{
    static string root="";
    static void Check(bool value,string condition){if(!value)throw new InvalidDataException(condition);}
    static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    static bool Within(string path)=>Path.GetFullPath(path).StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    [STAThread]static int Main(string[] args)
    {
        root=Path.GetFullPath(args.Single());
        Check(Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME")=="1"&&Path.GetFullPath(Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT")??"")==Path.Combine(root,"runtime"),"Explicit isolated runtime required");
        Check(Within(Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar)),"Temporary root must be isolated");
        Check(!File.Exists(Path.Combine(root,"RESULT.private.json")),"Use a fresh result");
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};int exit=1;
        app.Dispatcher.BeginInvoke(new Action(async()=>{try{await Run();exit=0;}catch(Exception e){File.WriteAllText(Path.Combine(root,"FAILED.private.json"),JsonSerializer.Serialize(new{type=e.GetType().Name,condition=e.Message}));}finally{app.Shutdown();}}));
        app.Run();return exit;
    }
    static async Task Run()
    {
        var dialogs=new Dialogs();using var vm=new ReferenceColorWorkspaceViewModel(dialogs);
        var project=Guid.NewGuid();vm.BindWorkflowProject(project);
        var hashes=new Dictionary<string,string>();
        foreach(var label in new[]{"A","B"})
        {
            var folder=Directory.CreateDirectory(Path.Combine(root,"sources",label)).FullName;var path=Path.Combine(folder,"FRAME.png");
            int width=1024,height=768;var pixels=new byte[width*height*3];for(int i=0;i<pixels.Length;i++)pixels[i]=(byte)((i+(label=="A"?31:97))%251);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width,height,96,96,PixelFormats.Rgb24,null,pixels,width*3)));
            using(var output=File.Create(path))encoder.Save(output);hashes[label]=Hash(path);
            Check(await vm.LoadTargetAsync(path),"Public LoadTargetAsync rejected synthetic image");
        }
        Check(vm.Targets.Count==2,"Expected two targets");foreach(var t in vm.Targets)t.IsSelected=true;
        int validations=0,handoffs=0;var delivered=new List<object>();
        vm.ValidateOnlineSelection=id=>{validations++;Check(id==project,"Wrong workflow during validation");return Task.FromResult<string?>(null);};
        vm.OpenOnlineSelection=paths=>
        {
            handoffs++;Check(paths.Count==2,"Retry must hand off two photos");
            foreach(var path in paths)
            {
                Check(Within(path)&&File.Exists(path),"Handoff file escaped or missing");
                var receipt=JsonSerializer.Deserialize<StudioExportReceipt>(File.ReadAllText(path+".kitao-export.json"))!;
                var target=vm.Targets.Single(t=>t.Id==receipt.StudioTargetId);
                Check(receipt.SelectionWorkflowProjectId==project&&receipt.SelectionVersion is not null,"Frozen workflow/version missing");
                Check(receipt.SourceHash==Hash(target.Path).ToUpperInvariant()||string.Equals(receipt.SourceHash,Hash(target.Path),StringComparison.OrdinalIgnoreCase),"Wrong source identity");
                Check(receipt.EditVersionId==target.ActiveEditVersionId&&receipt.SelectionVersion.Id==receipt.EditVersionId,"Wrong frozen active version");
                Check(string.Equals(receipt.OutputHash,Hash(path),StringComparison.OrdinalIgnoreCase),"Output hash mismatch");
                using var input=File.OpenRead(path);var f=BitmapDecoder.Create(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];Check(f.PixelWidth==1024&&f.PixelHeight==768,"Image dimensions changed");
                delivered.Add(new{targetId=target.Id,versionId=receipt.EditVersionId,sourceHash=receipt.SourceHash,outputHash=receipt.OutputHash,width=f.PixelWidth,height=f.PixelHeight,bits=f.Format.BitsPerPixel});
            }
            return Task.FromResult(true);
        };
        bool stopped=false,firstFileCompleted=false;double? cancelAt=null;var clock=Stopwatch.StartNew();
        System.ComponentModel.PropertyChangedEventHandler handler=(_,e)=>
        {
            if(e.PropertyName!=nameof(vm.ExportStatus)||stopped||!vm.IsExporting||!vm.ExportStatus.Contains("1 / 2"))return;
            var parent=Path.Combine(Path.GetTempPath(),"PixelTartPublishing");
            var files=Directory.GetFiles(parent,"*.png",SearchOption.AllDirectories);
            Check(files.Length==1&&File.Exists(files[0]+".kitao-export.json"),"Cancel checkpoint requires one completed intermediate and receipt");
            Check(vm.StopExportCommand.CanExecute(null),"Stop command must be publicly enabled");
            firstFileCompleted=true;stopped=true;cancelAt=clock.Elapsed.TotalMilliseconds;vm.StopExportCommand.Execute(null);
        };
        vm.PropertyChanged+=handler;Check(vm.PrepareOnlineSelectionCommand.CanExecute(null),"Prepare command must be enabled");
        await vm.PrepareOnlineSelectionCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(45));
        vm.PropertyChanged-=handler;
        var firstStatus=vm.ExportStatus;var cancelDone=clock.Elapsed.TotalMilliseconds;
        Check(stopped&&firstFileCompleted,"Actual cancellation checkpoint not reached");Check(handoffs==0,"Cancelled preparation must not hand off");
        Check(!vm.IsExporting&&!vm.StopExportCommand.CanExecute(null),"Export cancellation lifetime still active");
        Check(firstStatus=="已停止准备发布","Cancellation status missing");
        var parentRoot=Path.Combine(Path.GetTempPath(),"PixelTartPublishing");
        var firstManifests=Directory.GetFiles(parentRoot,"owner.json",SearchOption.AllDirectories).ToArray();Check(firstManifests.Length==1,"Expected one cancelled lease");
        AssertReleased(firstManifests);
        var retryClock=Stopwatch.StartNew();Check(vm.PrepareOnlineSelectionCommand.CanExecute(null),"Retry command not re-enabled");
        await vm.PrepareOnlineSelectionCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(45));
        Check(handoffs==1&&delivered.Count==2,"Retry did not complete exactly one valid handoff");Check(!vm.IsExporting,"Retry left exporting active");
        var allManifests=Directory.GetFiles(parentRoot,"owner.json",SearchOption.AllDirectories);Check(allManifests.Length==2,"Retry should own a separate staging lease");AssertReleased(allManifests);
        foreach(var label in hashes.Keys)Check(hashes[label]==Hash(Path.Combine(root,"sources",label,"FRAME.png")),"Source changed");
        Check(dialogs.Errors==0&&dialogs.Info==0,"Unexpected simulated-dialog error");
        File.WriteAllText(Path.Combine(root,"RESULT.private.json"),JsonSerializer.Serialize(new{status="PASS",scope="Component-level public commands on released RC4 assemblies; no normal window/button interaction",productVersion=FileVersionInfo.GetVersionInfo(typeof(ReferenceColorWorkspaceViewModel).Assembly.Location).ProductVersion,checks=new{cancelCheckpointOneComplete=true,publicStopEnabled=true,firstAttemptHandoffs=0,cancelledLeaseReleased=true,retryHandoffs=handoffs,retryFiles=delivered.Count,retryLeaseReleased=true,sourceHashesUnchanged=true,noStateInjection=true,noReflectionCommands=true},cancelLatencyMs=cancelDone-cancelAt,retryMs=retryClock.Elapsed.TotalMilliseconds,validationCalls=validations,cancelStatus=firstStatus,delivered,dialogStub=new{type="No-UI IDialogService",dialogs.Info,dialogs.Errors},handoffStub="Read and validate staged images/receipts only; return success; no album/cloud/network persistence",leaseCount=allManifests.Length},new JsonSerializerOptions{WriteIndented=true}));
    }
    static void AssertReleased(IEnumerable<string> paths)
    {
        foreach(var path in paths)
        {
            Check(Within(path),"Lease escaped isolated root");var m=JsonSerializer.Deserialize<PublishingIntermediateManifest>(File.ReadAllText(path))!;Check(m.State=="Released","Owned lease not released");
            foreach(var file in m.Files)Check(Within(file.Path)&&!File.Exists(file.Path),"Owned intermediate not cleaned");
            Check(!Directory.GetFiles(Path.GetDirectoryName(path)!,"*.tmp",SearchOption.AllDirectories).Any(),"Temporary output remains");
        }
    }
    sealed class Dialogs:IDialogService
    {
        public int Info,Errors;public string? ChooseFolder(string t,string? d=null)=>null;public IReadOnlyList<string> ChooseFiles(string t,string f,bool m=true)=>[];
        public string? ChooseSaveFile(string t,string f,string e,string? n=null)=>null;public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> ids)=>null;
        public void ShowInfo(string m){Info++;}public void ShowError(string m){Errors++;}public bool Confirm(string m,string t)=>false;public HelpAction ShowHelp()=>HelpAction.None;
        public void ShowFeedback(){}public RawFileEntry? ChooseRawCandidate(IReadOnlyList<RawFileEntry> c)=>null;public bool ShowMediaDetails(MediaSelectionItem i,bool a)=>false;public void RevealFile(string p)=>throw new InvalidOperationException("No external file UI allowed");
    }
}
