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
        nint main=0;Thread? watcher=null;using var watchCancel=new CancellationTokenSource();
        long triggerTicks=0;string? triggerFile=null;long triggerBytes=0;
        try
        {
            DeliveryWaitDarkroom();SelectOnly(null);
            main=Windows().Single(h=>AutomationElement.FromHandle(h).FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty,"SidebarSettingsButton"))!=null);
            GetWindowThreadProcessId(main,out var mainPid);if(mainPid!=app.Id)throw new IOException("Unowned main window");
            if(kind=="busy-selection")
            {
                InvokeVisibleId("PhotoSendOnlineSelection",ControlType.Button);
                Until(()=>Elements().Any(e=>Name(e,"PhotoSendOnlineSelection")&&!e.Current.IsOffscreen&&!e.Current.IsEnabled),"selection output command in progress",10);
            }
            else
            {
                Directory.CreateDirectory(P("busy-export"));
                watcher=new Thread(()=>
                {
                    while(!watchCancel.IsCancellationRequested&&!child.HasExited)
                    {
                        foreach(var file in Directory.GetFiles(P("busy-export"),"*",SearchOption.AllDirectories))
                        {
                            if(file.EndsWith(".json")||file.EndsWith(".lock")||File.Exists(file+".kitao-export.json"))continue;
                            try
                            {
                                var size=new FileInfo(file).Length;if(size<1024)continue;
                                GetWindowThreadProcessId(main,out var owner);if(owner!=child.Id)return;
                                triggerFile=Path.GetRelativePath(P("busy-export"),file);triggerBytes=size;triggerTicks=Stopwatch.GetTimestamp();
                                Write(kind+"-trigger.json",new{ownedPid=owner,relativeFile=triggerFile,bytes=size,
                                    qpcTicks=triggerTicks,qpcFrequency=Stopwatch.Frequency,completedReceiptAbsent=true});
                                PostMessage(main,0x10,0,0);return;
                            }catch(IOException){}
                        }
                        Thread.Sleep(2);
                    }
                }){IsBackground=true};watcher.Start();
                InvokeVisibleId("PhotoExport",ControlType.Button);Click("导出主变体…");Click("导出所选");FastBusyFolder(P("busy-export"));
                Until(()=>Interlocked.Read(ref triggerTicks)>0,"unfinished output bytes observed by native watcher",25);
            }
            // Normal product close button only. No injected command, model mutation or forced termination.
            if(kind=="busy-selection") { triggerTicks=Stopwatch.GetTimestamp();PostMessage(main,0x10,0,0); }
            nint message=0;
            Until(()=>{message=Windows().FirstOrDefault(h=>Cls(h)=="#32770" && NativeWindowText(h)=="光镜未关闭");return message!=0;},"actual OutputBusy message",12);
            var texts=new List<string>();EnumChildWindows(message,(h,_)=>{var text=NativeWindowText(h);if(text.Length>0)texts.Add(text);return true;},0);
            busyObserved=!app.HasExited&&texts.Contains("正在读取照片、送选或导出，请待任务结束后再关闭。");
            Write(kind+"-busy-message.json",new{ownedPid=app.Id,title=NativeWindowText(message),texts,windowStillAlive=!app.HasExited});
            File.WriteAllText(P("capture.txt"),kind);
            // Native MessageBox is a separate owned window; inventory is authoritative even if capture is behind it.
            PostMessage(message,0x111,1,0);
            Until(()=>!Windows().Contains(message),"owned busy message dismissed",8);
            if(kind=="busy-selection")
                Until(()=>Find(e=>Name(e,"OnlineUploadProxies")&&!e.Current.IsOffscreen)!=null,"selection completed after rejected close",120);
            else
            {
                Until(()=>Directory.GetFiles(P("busy-export"),"*.kitao-export.json").Length==2,"two TIFFs completed after rejected close",45);
                if(Find(e=>Name(e,"取消")&&e.Current.ControlType==ControlType.Button)!=null)Click("取消");
            }
            continued=!app.HasExited;PostMessage(main,0x10,0,0);
            if(!app.WaitForExit(25000))throw new IOException("Normal close after output completion did not finish");
            Write(kind+".json",new{status=busyObserved&&continued&&app.ExitCode==0?"PASS":"FAIL",outputBusyMessageObserved=busyObserved,
                windowRemainedOpen=true,outputCompletedAfterDismiss=continued,normalExit=true,exitCode=app.ExitCode,forcedKill=false,
                productVersion=FileVersionInfo.GetVersionInfo(executable).ProductVersion});return busyObserved&&continued&&app.ExitCode==0?0:1;
        }
        catch(Exception ex)
        {
            failure=ex.GetType().Name+": "+ex.Message;
            Write(kind+".json",new{status="BLOCKED",outputBusyMessageObserved=busyObserved,outputCompletedAfterDismiss=continued,error=failure,forcedKill=false});
            // A missed short busy interval is not a product failure. Wait for output before requesting ordinary close.
            if(!app.HasExited){Thread.Sleep(3000);try{foreach(var h in Windows().Where(h=>Cls(h)=="#32770"))PostMessage(h,0x111,NativeWindowText(h)=="光镜未关闭"?1:2,0);Thread.Sleep(1000);if(main!=0)PostMessage(main,0x10,0,0);app.WaitForExit(15000);}catch{}}
            return 1;
        }
        finally{watchCancel.Cancel();watcher?.Join(1000);if(!app.HasExited)Log("Owned busy probe retained; no forced shutdown.");}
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
