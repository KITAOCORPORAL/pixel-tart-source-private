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

internal static class Program
{
    const long Threshold=512L*1024*1024;
    static readonly JsonSerializerOptions Json=new(){WriteIndented=true};
    [DllImport("user32")]static extern nint GetThreadDesktop(uint id);
    [DllImport("kernel32")]static extern uint GetCurrentThreadId();
    [DllImport("user32",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformation(nint handle,int index,StringBuilder buffer,int length,out int used);
    [DllImport("user32",EntryPoint="GetUserObjectInformationW",ExactSpelling=true)]static extern bool DesktopFlag(nint handle,int index,out int flag,int length,out int used);
    static void Check(bool value,string message){if(!value)throw new InvalidDataException(message);}
    static string Hash(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();}
    static string Pixels(BitmapSource image)
    {
        var rgb=new FormatConvertedBitmap(image,PixelFormats.Rgb24,null,0);
        var bytes=new byte[rgb.PixelWidth*rgb.PixelHeight*3];rgb.CopyPixels(bytes,rgb.PixelWidth*3,0);
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }
    [STAThread]static int Main(string[] args)
    {
        if(args.Length!=1)return 2;var root=Path.GetFullPath(args[0]);int code=1;
        var app=new RAWSelectionAssistant.App();app.InitializeComponent();app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        app.Dispatcher.BeginInvoke(new Action(async()=>
        {
            try{await Run(root);code=0;}
            catch(Exception error){File.WriteAllText(Path.Combine(root,"failure.private.txt"),error.ToString());}
            finally{app.Shutdown(code);}
        }));app.Run();return code;
    }
    static async Task Run(string root)
    {
        var desktop=GetThreadDesktop(GetCurrentThreadId());var name=new StringBuilder(256);
        Check(GetUserObjectInformation(desktop,2,name,512,out _)&&name.ToString()==Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")&&name.ToString().StartsWith("KitaoQA_")&&DesktopFlag(desktop,6,out var input,4,out _)&&input==0,"Owned non-input desktop required");
        Check(Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME")=="1"&&Path.GetFullPath(Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT")??"")==Path.GetFullPath(Path.Combine(root,"runtime")),"Independent runtime required");
        var binding=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"binding.private.json"))).RootElement;
        var bound=new Dictionary<string,string>();
        foreach(var assembly in new[]{typeof(ReferenceColorWorkspaceViewModel).Assembly,typeof(ProfessionalRawDefinition).Assembly,typeof(PixelTart.Modules.AssetLibrary.AssetLibraryPage).Assembly})
        {
            var file=assembly.Location;var filename=Path.GetFileName(file);var sha=Hash(file);
            Check(sha==binding.GetProperty("binarySha256").GetProperty(filename).GetString(),"Production assembly binding differs");bound[filename]=sha;
        }
        var manifest=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"input.private.json"))).RootElement;
        var files=manifest.EnumerateArray().Select(p=>(Path:Path.Combine(root,p.GetProperty("name").GetString()!),Sha:p.GetProperty("sha256").GetString()!)).ToArray();
        Check(files.Length==6&&files.Select(x=>x.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count()==6&&files.Select(x=>x.Sha).Distinct().Count()==2,"Six isolated paths / two authorized contents required");
        foreach(var file in files)Check(Hash(file.Path)==file.Sha,"Source identity differs");
        var steps=new List<object>();var previews=new Dictionary<string,string>();bool exceeded=false;int visited=0;
        var clock=Stopwatch.StartNew();
        var vm=new ReferenceColorWorkspaceViewModel(new Dialogs());
        try
        {
            var project=Guid.NewGuid();var method=typeof(ReferenceColorWorkspaceViewModel).GetMethod("OpenIndexedProjectPhotosAsync",BindingFlags.Instance|BindingFlags.NonPublic)!;
            await (Task)method.Invoke(vm,new object[]{project,files.Select(x=>x.Path).ToArray(),(Func<bool>)(()=>true)})!;
            await Settled(vm);Check(vm.WorkflowProjectId==project&&vm.Targets.Count==6,"Project context changed");
            Record("opened",0);visited=1;
            for(int index=1;index<files.Length&&!exceeded;index++)
            {
                var target=vm.Targets.Single(t=>string.Equals(t.Path,files[index].Path,StringComparison.OrdinalIgnoreCase));
                await vm.ActivateTargetCommand.ExecuteAsync(target);await Settled(vm);Check(ReferenceEquals(vm.ActiveTarget,target),"Wrong photograph activated");
                Record("next",index);visited=index+1;
            }
            // Threshold proof stops adding photographs, but always verifies return/close.
            var first=vm.Targets.Single(t=>string.Equals(t.Path,files[0].Path,StringComparison.OrdinalIgnoreCase));
            await vm.ActivateTargetCommand.ExecuteAsync(first);await Settled(vm);Record("return-first",0);
            Check(Pixels(vm.TargetImage!)==previews[files[0].Sha],"Return-first preview pixels differ");
            await vm.SaveSessionAsync(Path.Combine(root,"project.ptstudio.json"));Record("saved",0);
            Check(await vm.FlushR53BeforeCloseAsync(),"Product close preparation rejected");
            vm.Dispose();Record("disposed",0);await Task.Delay(500);Record("disposed-plus-500ms",0);
            foreach(var file in files)Check(Hash(file.Path)==file.Sha,"Original changed after close");
            File.WriteAllText(Path.Combine(root,"result.json"),JsonSerializer.Serialize(new{status="OBSERVED",sourceCommit=binding.GetProperty("sourceCommit").GetString(),productionAssemblies=bound,thresholdBytes=Threshold,thresholdExceeded=exceeded,visitedPhotos=visited,totalPaths=6,distinctContents=2,projectIdentityPreserved=true,sourceFilesUnchanged=true,returnFirstPixelsExact=true,closed=true,noForcedGc=true,crashDemonstrated=false,scope="Actual ordinary product workspace sequential legacy RAW activation; reference accounting, not total process/GPU memory",steps},Json));
        }
        finally{vm.Dispose();}
        void Record(string phase,int index)
        {
            var retained=vm.Targets.Where(t=>t.RawMaster is not null).ToArray();
            var seen=new HashSet<object>(ReferenceEqualityComparer.Instance);long bytes=0;
            var masters=new List<object>();
            foreach(var target in retained)
            {
                var master=target.RawMaster!;long size=(long)master.Image.Rgb32.Length*sizeof(float);
                if(seen.Add(master.Image))bytes+=size;
                masters.Add(new{slot=Array.FindIndex(files,f=>string.Equals(f.Path,target.Path,StringComparison.OrdinalIgnoreCase)),width=master.Width,height=master.Height,bytes=size,sourceSha256=master.SourceSha256,master.DecodeGenerationId});
            }
            exceeded|=bytes>Threshold;
            string? pixel=vm.TargetImage is{} image?Pixels(image):null;
            if(phase is "opened" or "next")
            {
                Check(vm.ActiveTarget!.RawDefinition is null,"Expected legacy RAW path, no new processing definition");
                if(previews.TryGetValue(files[index].Sha,out var prior))Check(pixel==prior,"Same-content photographs show different pixels");
                else previews.Add(files[index].Sha,pixel!);
            }
            var sourceIntact=files.All(f=>Hash(f.Path)==f.Sha);
            Check(sourceIntact,"Source changed at step");
            var process=Process.GetCurrentProcess();process.Refresh();
            var row=new{phase,index,elapsedMs=clock.Elapsed.TotalMilliseconds,rawMasterTargets=retained.Length,uniqueRawPixelBuffers=seen.Count,rawMasterStrongBytes=bytes,linearMasterTargets=vm.Targets.Count(t=>t.LinearRawMaster is not null),currentPixelSha256=pixel,activeSlot=vm.ActiveTarget is null?-1:Array.FindIndex(files,f=>string.Equals(f.Path,vm.ActiveTarget.Path,StringComparison.OrdinalIgnoreCase)),sourceFilesUnchanged=sourceIntact,privateBytes=process.PrivateMemorySize64,workingSetBytes=process.WorkingSet64,masters};
            steps.Add(row);File.AppendAllText(Path.Combine(root,"steps.jsonl"),JsonSerializer.Serialize(row)+"\n");
        }
    }
    static async Task Settled(ReferenceColorWorkspaceViewModel vm)
    {
        var end=DateTime.UtcNow.AddSeconds(35);do{await Task.Delay(50);await vm.RawLocalPreviewWork;}while((vm.IsLoading||!vm.Editor.IsSettled)&&DateTime.UtcNow<end);
        Check(!vm.IsLoading&&vm.Editor.IsSettled&&vm.TargetImage is not null,vm.StatusText);
        var work=(Task)typeof(ReferenceColorWorkspaceViewModel).GetProperty("ProjectThumbnailWork",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(vm)!;await work;
    }
    sealed class Dialogs:IDialogService
    {
        public IReadOnlyList<string> ChooseFiles(string t,string f,bool m)=>[];public string? ChooseFolder(string t,string? initialDirectory=null)=>null;public string? ChooseSaveFile(string t,string f,string e,string? suggestedFileName=null)=>null;public bool Confirm(string m,string t)=>false;public void ShowInfo(string m){}public void ShowError(string m){}public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> ids)=>ids;public HelpAction ShowHelp()=>HelpAction.None;public void ShowFeedback(){}public RawFileEntry? ChooseRawCandidate(IReadOnlyList<RawFileEntry> c)=>null;public bool ShowMediaDetails(MediaSelectionItem i,bool b)=>false;public void RevealFile(string p){}
    }
}
