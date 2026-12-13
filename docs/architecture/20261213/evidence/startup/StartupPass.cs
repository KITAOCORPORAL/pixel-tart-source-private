using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Automation;

internal static partial class Driver
{
    [STAThread] static int Main(string[] args)
    {
        if(args.Length!=2)return 2;root=Path.GetFullPath(args[0]);exe=Path.GetFullPath(args[1]);
        if(Directory.Exists(root))return 5;Directory.CreateDirectory(root);desktop=GetThreadDesktop(GetCurrentThreadId());
        var name=new StringBuilder(256);GetUserObjectInformation(desktop,2,name,512,out _);
        if(!name.ToString().StartsWith("KitaoQA_")||name.ToString()!=Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")||!DesktopFlag(desktop,6,out var input,4,out _)||input!=0)return 4;
        try
        {
            foreach(var part in new[]{"runtime","runtime-local","runtime-temp"})Directory.CreateDirectory(P(part));
            var si=new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)!};
            foreach(var key in si.Environment.Keys.Where(k=>k.StartsWith("PIXELTART_",StringComparison.OrdinalIgnoreCase)||k.StartsWith("PIXEL_TART_",StringComparison.OrdinalIgnoreCase)||k.StartsWith("KITAO_",StringComparison.OrdinalIgnoreCase)||k=="DOTNET_STARTUP_HOOKS").ToArray())si.Environment.Remove(key);
            si.Environment["PIXEL_TART_ISOLATED_RUNTIME"]="1";si.Environment["PIXEL_TART_ISOLATED_RUNTIME_ROOT"]=P("runtime");
            si.Environment["LOCALAPPDATA"]=P("runtime-local");si.Environment["TEMP"]=si.Environment["TMP"]=P("runtime-temp");
            si.Environment["KITAO_QA_CREATED_DESKTOP"]=Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP");
            si.Environment["ARCH_CAPTURE_ROOT"]=root;si.Environment["DOTNET_STARTUP_HOOKS"]=Path.Combine(AppContext.BaseDirectory,"WindowCapture.dll");
            var elapsed=Stopwatch.StartNew();app=Process.Start(si)!;StartWatchCloseGuard();
            var start=app.StartTime.ToUniversalTime();
            Until(()=>Find("WorkbenchRoot") is not null&&Find("关闭窗口",ControlType.Button) is not null,"Visible ordinary workbench",45);
            var observed=DateTime.UtcNow;var visibleMs=elapsed.Elapsed.TotalMilliseconds;
            // Readiness is an external UIAutomation observation, not a render fence.
            // Capture is deliberately requested after the timing marker and separately timed.
            var captureTimer=Stopwatch.StartNew();Capture("workbench-visible");var captureMs=captureTimer.Elapsed.TotalMilliseconds;
            var close=Stopwatch.StartNew();Click("关闭窗口",ControlType.Button);
            if(!app.WaitForExit(30000)||app.ExitCode!=0)throw new IOException("Normal close did not exit with zero");
            for(int i=0;i<30&&!File.Exists(P("memory-result.json"));i++)Thread.Sleep(100);
            Write("RESULT.json",new{status="PASS",processStartedUtc=start,readinessObservedUtc=observed,
                processStartToWorkbenchObservedMs=(observed-start).TotalMilliseconds,launchCallToWorkbenchObservedMs=visibleMs,
                requestedScreenshotAfterReadinessMs=captureMs,normalCloseMs=close.Elapsed.TotalMilliseconds,
                visibleWorkbenchAndCloseControls=true,privateNonInputDesktop=true,exitCode=app.ExitCode,
                productVersion=FileVersionInfo.GetVersionInfo(exe).ProductVersion,
                exeSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(exe))).ToLowerInvariant(),forcedKill=false});
            return 0;
        }
        catch(Exception error){Write("FAILURE.json",new{status="FAIL",errorType=error.GetType().Name});return 1;}
        finally{if(app is not null&&!app.HasExited){try{app.CloseMainWindow();app.WaitForExit(10000);}catch{}}}
    }
}
