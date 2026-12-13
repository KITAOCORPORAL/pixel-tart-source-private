using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Security.Cryptography;
using System.Windows.Automation;

internal static class CancelEntry
{
    [STAThread] static int Main(string[] args) => Driver.CancelPass(args);
}
internal static partial class Driver
{
    static AutomationElement? ExactVisible(string label, bool help=false, bool enabled=true)
    {
        foreach(var h in Windows())try
        {
            var property=help?AutomationElement.HelpTextProperty:AutomationElement.NameProperty;
            var query=new AndCondition(new PropertyCondition(property,label),new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button));
            foreach(AutomationElement e in AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants,query))
                try{var c=e.Current;if(!c.IsOffscreen&&c.BoundingRectangle.Width>0&&c.BoundingRectangle.Height>0&&(!enabled||c.IsEnabled)&&e.TryGetCurrentPattern(InvokePattern.Pattern,out _))return e;}
                catch(Exception error)when(error is ElementNotEnabledException or ElementNotAvailableException or InvalidOperationException){}
        }catch(Exception error)when(error is ElementNotEnabledException or ElementNotAvailableException or InvalidOperationException){}
        return null;
    }
    static void InvokeExact(AutomationElement button)=>ThreadPool.QueueUserWorkItem(_=>{try{((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();}catch(Exception e){Log("exact invoke "+e.GetType().Name);}});
    public static int CancelPass(string[] args)
    {
        root=Path.GetFullPath(args[0]); executable=Path.GetFullPath(args[1]); work=P("project.ptstudio.json");
        string stage=args.Length>3?args[3]:"cancel";bool fresh=stage=="fresh";
        desktop=GetThreadDesktop(GetCurrentThreadId());
        var input=OpenInputDesktop(0,false,1);var name=DesktopName(desktop);
        var allowed=input!=0&&name!=DesktopName(input)&&name==Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")&&name.StartsWith("KitaoQA_");
        if(input!=0)CloseDesktop(input);
        if(!allowed||!File.Exists(P("isolated-test.json"))||File.Exists(P(stage+"-launch.json")))return 4;
        var start=new ProcessStartInfo(executable){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(executable)!};
        foreach(var k in start.Environment.Keys.Where(k=>k.StartsWith("PIXELTART_")||k.StartsWith("PIXEL_TART_")||k.StartsWith("KITAO_")||k.StartsWith("SONY_")).ToArray())start.Environment.Remove(k);
        start.Environment["PIXEL_TART_ISOLATED_RUNTIME"]="1";start.Environment["PIXEL_TART_ISOLATED_RUNTIME_ROOT"]=P("runtime");
        start.Environment["LOCALAPPDATA"]=P("runtime-local");start.Environment["TEMP"]=start.Environment["TMP"]=P("runtime-temp");
        start.Environment["DOTNET_STARTUP_HOOKS"]=Path.GetFullPath(args[2]);start.Environment["KITAO_SPLIT_OBSERVATION"]=root;
        if(!fresh){start.ArgumentList.Add("--workflow-project="+Doc(work).GetProperty("workflowProjectId").GetGuid());start.ArgumentList.Add("--studio-resume="+work);}
        app=Process.Start(start)!;var guard=new Thread(()=>Guard(stage,app)){IsBackground=true};guard.Start();
        Write(stage+"-launch.json",new {app.Id,creationUtc=app.StartTime.ToUniversalTime(),version=FileVersionInfo.GetVersionInfo(executable).ProductVersion});
        try
        {
            if(fresh){Mark("fresh independent two-photo project");StartFresh();Shortcut(27);Click("关闭窗口");if(!app.WaitForExit(22000))throw new IOException("Fresh normal close pending");guard.Join();return 0;}
            DeliveryWaitDarkroom();
            if(File.Exists(P("blocked-raw.json")))throw new IOException("RAW entry blocked");
            var before=Doc(work);var ids=before.GetProperty("targets").EnumerateArray().Select(x=>x.GetProperty("id").GetGuid()).ToArray();
            var legacy=ExactVisible("工作台（旧版工作区）",help:true)??ExactVisible("旧版工作区");
            if(legacy is null){Write("RESULT.private.json",new{status="BLOCKED",reason="No visible ordinary legacy workspace switch",cancelInvoked=false,retryInvoked=false});Click("关闭窗口");app.WaitForExit(22000);guard.Join();return 0;}
            InvokeExact(legacy);AutomationElement? button=null;
            Until(()=>(button=ExactVisible("发送所选编辑结果到客户选片"))!=null,"legacy visible send entry",20);
            Write("legacy-entry.json",new{visible=true,sendEnabled=button!.Current.IsEnabled,switchUsed="normal visible legacy workspace button"});
            var timer=Stopwatch.StartNew();
            InvokeExact(button!);
            var observations=new List<object>();AutomationElement? stop=null;bool pageReached=false;
            for(int i=0;i<100&&timer.Elapsed.TotalSeconds<10;i++)
            {
                stop=ExactVisible("停止导出")??ExactVisible("Stop export");
                if(stop is not null)
                {
                    var c=stop.Current;observations.Add(new{ms=timer.Elapsed.TotalMilliseconds,name=c.Name,enabled=c.IsEnabled,width=c.BoundingRectangle.Width,height=c.BoundingRectangle.Height});
                }
                pageReached=ExactVisible("上传代理图") is not null;
                if(stop!=null)break;if(pageReached)break;Thread.Sleep(20);
            }
            bool cancelled=false,retried=false;
            if(stop!=null)
            {
                InvokeExact(stop);cancelled=true;
                Until(()=>ExactVisible("停止导出") is null&&ExactVisible("发送所选编辑结果到客户选片") is not null,"preparation stopped",35);
                var store=P("runtime/OnlineSelection/workspace.json");int albums=0;if(File.Exists(store))using(var d=JsonDocument.Parse(File.ReadAllBytes(store)))albums=d.RootElement.GetProperty("Projects").GetArrayLength();
                Write("cancelled.json",new{stopGone=true,sendEnabled=true,albumsBeforeRetry=albums});
                InvokeExact(ExactVisible("发送所选编辑结果到客户选片")!);
                SelectionControl("OnlineUploadProxies");retried=true;
            }
            try{Inventory("final-ui.private.json");}catch{}
            Write("RESULT.private.json",new {status=cancelled&&retried?"PASS":"BLOCKED",reason=cancelled?"Visible stop invoked, preparation retry reached local upload page":"No visible enabled StopExport command before local selection page; cancellation not invoked",visibleStopObservations=observations,localSelectionReached=pageReached||retried,cancelInvoked=cancelled,retryInvoked=retried,noUploadInvoked=true,noServiceStarted=true,selectedTargetIds=ids,elapsedMs=timer.Elapsed.TotalMilliseconds,sourceHashes=new[]{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(P("sources/A/FRAME.ARW")))),Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(P("sources/B/FRAME.ARW"))))}});
            Click("关闭窗口");if(!app.WaitForExit(22000))throw new IOException("Normal close not complete");guard.Join();return 0;
        }
        catch(Exception ex)
        {
            Log(ex.ToString());try{Inventory("failure-ui.private.json");}catch{}
            if(!app.HasExited){app.CloseMainWindow();app.WaitForExit(5000);}if(app.HasExited)guard.Join();return 1;
        }
    }
}
