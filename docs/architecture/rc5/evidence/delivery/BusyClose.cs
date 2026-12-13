using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Automation;

internal static partial class Driver
{
    static int BusyClose(string kind)
    {
        var start=new ProcessStartInfo(executable){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(executable)!};
        start.Environment["PIXEL_TART_ISOLATED_RUNTIME"]="1";start.Environment["PIXEL_TART_ISOLATED_RUNTIME_ROOT"]=P("runtime");
        start.Environment["LOCALAPPDATA"]=P("runtime-local");start.Environment["TMP"]=start.Environment["TEMP"]=P("runtime-temp");
        start.Environment["ARCH_CAPTURE_ROOT"]=root;
        start.Environment["DOTNET_STARTUP_HOOKS"]=Environment.GetEnvironmentVariable("GJ_RC5_CAPTURE_HOOK");
        start.ArgumentList.Add("--workflow-project="+Doc(work).GetProperty("workflowProjectId").GetGuid());start.ArgumentList.Add("--studio-resume="+work);
        app=Process.Start(start)!;var child=app;
        Write(kind+"-launch.private.json",new{child.Id,creationUtc=child.StartTime.ToUniversalTime(),version=FileVersionInfo.GetVersionInfo(executable).ProductVersion,desktop=DesktopName(desktop)});
        bool busyObserved=false,continued=false;string? failure=null;
        try
        {
            DeliveryWaitDarkroom();SelectOnly(null);
            if(kind=="busy-selection")
            {
                InvokeVisibleId("PhotoSendOnlineSelection",ControlType.Button);
                Until(()=>Elements().Any(e=>Name(e,"PhotoSendOnlineSelection")&&!e.Current.IsOffscreen&&!e.Current.IsEnabled),"selection output command in progress",10);
            }
            else
            {
                Directory.CreateDirectory(P("busy-export"));InvokeVisibleId("PhotoExport",ControlType.Button);Click("导出主变体…");Click("导出所选");FastBusyFolder(P("busy-export"));
            }
            // Normal product close button only. No injected command, model mutation or forced termination.
            Press("关闭窗口");
            nint message=0;
            Until(()=>{message=Windows().FirstOrDefault(h=>Cls(h)=="#32770" && NativeWindowText(h)=="光镜未关闭");return message!=0;},"actual OutputBusy message",12);
            var texts=new List<string>();EnumChildWindows(message,(h,_)=>{var text=NativeWindowText(h);if(text.Length>0)texts.Add(text);return true;},0);
            busyObserved=!app.HasExited&&texts.Contains("正在读取照片、送选或导出，请待任务结束后再关闭。");
            Write(kind+"-busy-message.json",new{ownedPid=app.Id,title=NativeWindowText(message),texts,windowStillAlive=!app.HasExited});
            try{Inventory(kind+"-busy-ui.private.json");}catch{}
            File.WriteAllText(P("capture.txt"),kind);
            // Native MessageBox is a separate owned window; inventory is authoritative even if capture is behind it.
            PostMessage(message,0x111,2,0);
            Until(()=>!Windows().Contains(message),"owned busy message dismissed",8);
            if(kind=="busy-selection")
                Until(()=>Find(e=>Name(e,"OnlineUploadProxies")&&!e.Current.IsOffscreen)!=null,"selection completed after rejected close",120);
            else
            {
                Until(()=>Directory.GetFiles(P("busy-export"),"*.kitao-export.json").Length==2,"two TIFFs completed after rejected close",120);
                if(Find(e=>Name(e,"取消")&&e.Current.ControlType==ControlType.Button)!=null)Click("取消");
            }
            continued=!app.HasExited;Press("关闭窗口");
            if(!app.WaitForExit(25000))throw new IOException("Normal close after output completion did not finish");
            Write(kind+".json",new{status=busyObserved&&continued&&app.ExitCode==0?"PASS":"FAIL",outputBusyMessageObserved=busyObserved,
                windowRemainedOpen=true,outputCompletedAfterDismiss=continued,normalExit=true,exitCode=app.ExitCode,forcedKill=false,
                productVersion=FileVersionInfo.GetVersionInfo(executable).ProductVersion});return busyObserved&&continued&&app.ExitCode==0?0:1;
        }
        catch(Exception ex)
        {
            failure=ex.GetType().Name+": "+ex.Message;try{Inventory(kind+"-blocked-ui.private.json");}catch{}
            Write(kind+".json",new{status="BLOCKED",outputBusyMessageObserved=busyObserved,outputCompletedAfterDismiss=continued,error=failure,forcedKill=false});
            // A missed short busy interval is not a product failure. Wait for output before requesting ordinary close.
            if(!app.HasExited){Thread.Sleep(8000);try{var cancel=Find(e=>Name(e,"取消")&&e.Current.ControlType==ControlType.Button);if(cancel!=null)Click("取消");Press("关闭窗口");app.WaitForExit(25000);}catch{}}
            return 1;
        }
        finally{if(!app.HasExited)Log("Owned busy probe retained; no forced shutdown.");}
    }

    static string NativeWindowText(nint handle)
    {
        var text=new StringBuilder(2048);ReadText(handle,13,text.Capacity,text,2,1000,out _);return text.ToString();
    }

    static void FastBusyFolder(string path)
    {
        nint dlg=0,edit=0,ok=0;
        Until(()=>{dlg=Windows().FirstOrDefault(h=>Cls(h)=="#32770");if(dlg==0)return false;EnumChildWindows(dlg,(h,_)=>
        {if(Cls(h)=="Edit")for(var at=h;at!=0&&at!=dlg;at=GetParent(at))if(GetDlgCtrlID(at)==1152){edit=h;break;}if(Cls(h)=="Button"&&GetDlgCtrlID(h)==1)ok=h;return true;},0);return edit!=0&&ok!=0;},"owned export folder");
        if(SendMessageTimeout(edit,12,0,path,2,2000,out _)==0)throw new IOException("Picker path timeout");PostMessage(dlg,0x111,1,ok);
        Thread.Sleep(500);if(Windows().Contains(dlg))PostMessage(dlg,0x111,1,ok);
        Until(()=>!Windows().Contains(dlg),"export picker closed",8);
    }
}
