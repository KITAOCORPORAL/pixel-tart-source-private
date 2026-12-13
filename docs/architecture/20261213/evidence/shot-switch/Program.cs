using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Threading;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Utilities;
using RAWSelectionAssistant.ViewModels;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if(args.Length!=4||args[3] is not("reproduced" or "fixed"))throw new ArgumentException("Supply product directory, new isolated case directory, expected commit, reproduced|fixed.");
        var product=Path.GetFullPath(args[0]);var root=Path.GetFullPath(args[1]);
        var commit=args[2];var expected=args[3];
        if(commit.Length!=40||commit.Any(c=>!Uri.IsHexDigit(c)))throw new ArgumentException("Expected full commit SHA.");
        if(Directory.Exists(root)||File.Exists(root))throw new IOException("Use a new case root.");
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("PIXEL_TART_HUMAN_ACCEPTANCE",null);
        Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME","1");
        Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT",root);
        Environment.SetEnvironmentVariable("LOCALAPPDATA",Path.Combine(root,"local"));
        Environment.SetEnvironmentVariable("APPDATA",Path.Combine(root,"roaming"));
        Environment.SetEnvironmentVariable("TEMP",Path.Combine(root,"temp"));
        Environment.SetEnvironmentVariable("TMP",Path.Combine(root,"temp"));
        Directory.CreateDirectory(Path.Combine(root,"temp"));
        AssemblyLoadContext.Default.Resolving+=(_,name)=>{
            var file=Path.Combine(product,name.Name+".dll");return File.Exists(file)?AssemblyLoadContext.Default.LoadFromAssemblyPath(file):null;
        };
        var dispatcher=Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        int exit=2;
        dispatcher.BeginInvoke(async ()=>{
            try { exit=await Run(root,product,commit,expected); }
            catch(Exception e){File.WriteAllText(Path.Combine(root,"ERROR.json"),JsonSerializer.Serialize(new{errorType=e.GetType().Name}));Console.WriteLine(e.GetType().Name);}
            finally {dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);}
        });
        Dispatcher.Run();return exit;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static async Task<int> Run(string root,string product,string commit,string expected)
    {
        if(Path.GetFullPath(AppDataPaths.Root)!=root)throw new InvalidOperationException("Isolation failed.");
        var project=Guid.NewGuid();var a=Guid.NewGuid();var b=Guid.NewGuid();var now=DateTimeOffset.UtcNow;
        var shots=new ProjectShotStore(Path.Combine(AppDataPaths.DataDirectory,"ProjectShots"));
        var planning=new PlanningProjectStore(Path.Combine(AppDataPaths.DataDirectory,"ProjectPlanning"));
        await shots.SaveCatalogAsync(new(project,[new(a,project,0,"A",ProjectShotStatus.NotStarted,null,null,[],now,now),new(b,project,1,"B",ProjectShotStatus.NotStarted,null,null,[],now,now)]));
        await planning.SetCurrentShotAsync(project,a);
        var context=await new PlanningExecutionContextService(shots,planning,new(Path.Combine(root,"visual")),new(Path.Combine(root,"looks"))).BuildAsync(project);
        // Same production constructor pattern as bounded TetherProjectRefreshTests.
        // No camera adapter/repository is invoked; no database or app is created.
        var vm=new TetherCaptureViewModel(null!,null!,null!,null!,null!);
        await vm.ApplyExecutionContextAsync(context);
        var first=new {ui=vm.ShotExecution.Current?.ShotId,stored=(await planning.LoadAsync(project)).CurrentShotId,capture=vm.CaptureContext?.CurrentShotId};
        var oldAsset=Guid.NewGuid();var asset=Guid.NewGuid();var contexts=new TetherCaptureContextStore(Path.Combine(root,"capture-contexts"));
        if(vm.CaptureContext is{} oldContext && oldContext.ProjectId==project)await contexts.FreezeAsync(oldAsset,oldContext);
        string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        var oldFile=Path.Combine(root,"capture-contexts",oldAsset.ToString("N")+".json");
        var oldHash=Hash(oldFile);
        var canNext=vm.ShotExecution.NextShotCommand.CanExecute(null);
        await vm.ShotExecution.NextShotCommand.ExecuteAsync(null);
        var next=new {ui=vm.ShotExecution.Current?.ShotId,stored=(await planning.LoadAsync(project)).CurrentShotId,capture=vm.CaptureContext?.CurrentShotId};
        // Exact context branch used by App.CaptureDiscovered. This invokes the
        // actual published FreezeAsync, without inventing image or DB receipts.
        if(vm.CaptureContext is{} captured && captured.ProjectId==project)await contexts.FreezeAsync(asset,captured);
        var frozen=await contexts.LoadAsync(asset);
        // A replay arriving after the switch must not rewrite a previously frozen asset.
        if(vm.CaptureContext is{} replay)await contexts.FreezeAsync(oldAsset,replay);
        var frozenOld=await contexts.LoadAsync(oldAsset);
        var assembly=typeof(TetherCaptureViewModel).Assembly;
        var version=assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var versionMatches=version=="2.3.0+"+commit;
        var oldPreserved=frozenOld?.CurrentShotId==a&&Hash(oldFile)==oldHash;
        var isReproduced=next.capture==a&&frozen?.CurrentShotId==a;
        var isFixed=next.capture==b&&frozen?.CurrentShotId==b;
        var identityAccurate=frozen?.ProjectId==project&&frozenOld?.ProjectId==project&&asset!=oldAsset;
        var passed=versionMatches&&first.ui==a&&first.stored==a&&first.capture==a&&canNext&&next.ui==b&&next.stored==b&&oldPreserved&&identityAccurate&&(expected=="fixed"?isFixed:isReproduced);
        var report=new{
            status=passed?(expected=="fixed"?"FIX_VERIFIED":"REPRODUCED"):"EXPECTATION_FAILED",expected,expectedCommit=commit,versionMatches,productVersion=version,
            productSha256=Hash(Path.Combine(product,"KitaoPhotoSelector.dll")),coreSha256=Hash(Path.Combine(product,"RAWSelectionAssistant.Core.dll")),
            initial=new{uiIsA=first.ui==a,storedIsA=first.stored==a,captureIsA=first.capture==a},
            afterNext=new{canNext,uiIsB=next.ui==b,storedIsB=next.stored==b,captureStillA=next.capture==a,frozenNewAssetIsA=frozen?.CurrentShotId==a},
            freezeChecks=new{oldAssetRemainsA=oldPreserved,newAssetIsB=frozen?.CurrentShotId==b,distinctAssetIdsAndProjectIdentity=identityAccurate},
            identities=new{projectId=project,shotA=a,shotB=b,oldAssetId=oldAsset,newAssetId=asset,oldFrozenShotId=frozenOld?.CurrentShotId,newFrozenShotId=frozen?.CurrentShotId},
            noDatabaseCreated=!Directory.EnumerateFiles(root,"*.db",SearchOption.AllDirectories).Any(),
            scope="Actual supplied published VM ApplyExecutionContextAsync and NextShotCommand; exact discovery context branch and actual FreezeAsync. No product window, camera, photo, SQLite, browser, or user data.",
            limitation="This proves VM/context mismatch and next-discovery snapshot identity. No claim that a real capture/import/export was executed."
        };
        File.WriteAllText(Path.Combine(root,"RESULT.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine(JsonSerializer.Serialize(report));
        return passed?0:1;
    }
}
