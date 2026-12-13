using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Automation;
using System.Security.Cryptography;
internal static partial class Driver
{
    const string NameOfProject="索尼 RAW 普通入口实拍交付";
    static AutomationElement VisibleName(string label, ControlType? type=null) => Wait(e=>Name(e,label) && !e.Current.IsOffscreen && (type==null || e.Current.ControlType==type),label,20);
    static void Press(string label)
    {
        var item=VisibleName(label);
        if(item.TryGetCurrentPattern(InvokePattern.Pattern,out var invoke)) {ThreadPool.QueueUserWorkItem(_=>{try{((InvokePattern)invoke).Invoke();}catch(ElementNotAvailableException){}});}
        else if(item.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var expand)) ((ExpandCollapsePattern)expand).Expand();
        else throw new InvalidDataException("No normal action for "+label);
        Log("visible "+label);
    }
    static void Inventory(string file)
    {
        var values=Elements().Where(e=>!e.Current.IsOffscreen).Select(e=>new {id=e.Current.AutomationId,n=e.Current.Name,type=e.Current.ControlType.ProgrammaticName,enabled=e.Current.IsEnabled}).Where(r=>r.id!=""||r.n!="").ToArray();Write(file,values);
    }
    static void StartFresh()
    {
        Wait(e=>!e.Current.IsOffscreen && e.Current.ControlType==ControlType.Button,"ordinary window",42);
        Inventory("initial-ui.json");
        Shortcut('N', true);
        VisibleName("添加照片来源目录", ControlType.Button);
        Press("4  输出交付");
        var field=VisibleName("ProjectNameInput",ControlType.Edit);((ValuePattern)field.GetCurrentPattern(ValuePattern.Pattern)).SetValue(NameOfProject);
        Press("1  来源与索引");
        Press("添加照片来源目录");Folder(P("sources"));
        var importUtc=DateTime.UtcNow;var t=Stopwatch.StartNew();MemoryMark("scan indexed originals");Press("ScanButton");
        Until(()=>Elements().Any(e=>!e.Current.IsOffscreen && e.Current.Name.Contains("2") && e.Current.Name.Contains("索引")),"two indexed RAW files",30);
        MemoryMark("scan result visible");
        Inventory("scanned-ui.json");
        if(Find(e=>Name(e,"WorkflowEditIndexedPhotos")&&!e.Current.IsOffscreen)==null)Press("1  来源与索引");
        var editUtc=DateTime.UtcNow;var editing=Stopwatch.StartNew();
        var ticket=P("snap-request.txt"); File.WriteAllText(ticket,"first-preview");
        MemoryMark("enter darkroom from index");Press("WorkflowEditIndexedPhotos");
        Until(()=>Elements().Any(e=>!e.Current.IsOffscreen && (e.Current.Name.Contains("没有可编辑的索引 JPEG") || Name(e,"PhotoExport"))),"edit indexed result",25);
        Inventory("edit-indexed-ui.json");
        var error=Find(e=>!e.Current.IsOffscreen && e.Current.Name.Contains("没有可编辑的索引 JPEG"));
        if(error!=null){Write("blocked-raw.json",new {reason=error.Current.Name, indexedFiles=Directory.GetFiles(P("sources"),"*.arw",SearchOption.AllDirectories).Length,elapsedBeforeRejectionMs=t.ElapsedMilliseconds});return;}
        var pix=P("snap-first-preview.json");Until(()=>File.Exists(pix),"first rendered photo preview",90);
        MemoryMark("first darkroom pixels visible");
        var snap=Doc(pix); var observed=DateTime.UtcNow;
        var card=UpperCards().First(); var clickable=card.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.NameProperty,"★")).Cast<AutomationElement>().Any(e=>!e.Current.IsOffscreen && e.Current.IsEnabled);
        if(!clickable || !snap.GetProperty("rgb").EnumerateArray().Any(v=>v.ValueKind==JsonValueKind.Array))throw new InvalidDataException("first photo/display actions unavailable");
        Write("raw-entry.json", new {importToFirstUiCheckMs=t.ElapsedMilliseconds,editToFirstUiCheckMs=editing.ElapsedMilliseconds,scanInvokedUtc=importUtc,editInvokedUtc=editUtc,observerFrameUtc=File.GetLastWriteTimeUtc(pix),scanToFrameMs=(File.GetLastWriteTimeUtc(pix)-importUtc).TotalMilliseconds,editToFrameMs=(File.GetLastWriteTimeUtc(pix)-editUtc).TotalMilliseconds,observedUtc=observed,firstTargetStarsEnabled=clickable,frame=snap});
        UpperSave("initial-work",d=>d.GetProperty("targets").GetArrayLength()==2);
        RateUpper("A",4);RateUpper("B",5);
    }
    [STAThread] static int Main(string[] args)
    {
        root=Path.GetFullPath(args[0]);executable=Path.GetFullPath(args[1]);work=P("project.ptstudio.json"); desktop=GetThreadDesktop(GetCurrentThreadId());
        var input=OpenInputDesktop(0,false,1);var name=DesktopName(desktop);var allow=name!=DesktopName(input)&&name==Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")&&name.StartsWith("KitaoQA_");if(input!=0)CloseDesktop(input);if(!allow){Log("private desktop validation: "+name+" / scheduled "+Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP"));return 4;}
        if(args.Length==3 && args[2]=="rc5-selection") return SelectionPass(true);
        if(args.Length==3 && args[2] is "busy-tiff" or "busy-selection")return BusyClose(args[2]);
        if(args.Length==3 && args[2]=="history-delivery") return RunPass("history-delivery",true,HistoryDelivery)?0:1;
        if(args.Length==3 && args[2]=="history-read") return RunPass("history-read",true,()=>
        {
            DeliveryWaitDarkroom();Click("PrimaryNavigationHistory");
            var grid=Wait(e=>e.Current.ControlType==ControlType.DataGrid&&!e.Current.IsOffscreen,"actual project history table",30);
            Until(()=>grid.FindAll(TreeScope.Descendants,Condition.TrueCondition).Cast<AutomationElement>()
                .Any(e=>e.Current.Name==NameOfProject&&!e.Current.IsOffscreen),"saved project visible in history",30);
            var cells=grid.FindAll(TreeScope.Descendants,Condition.TrueCondition).Cast<AutomationElement>()
                .Where(e=>!e.Current.IsOffscreen).Select(e=>new{e.Current.Name,type=e.Current.ControlType.ProgrammaticName}).ToArray();
            Write("history-read-ui.private.json",cells);
            File.WriteAllText(P("capture.txt"),"history-read");Until(()=>File.Exists(P("history-read.png")),"rendered history screenshot",10);
            Write("history-read.json",new{status="PASS",projectName=NameOfProject,visibleProject=true,readOnlyTable=true,project=Doc(work).GetProperty("workflowProjectId").GetGuid()});
        })?0:1;
        if(args.Length==3 && args[2]=="rc5-raw-recover") return RunPass("raw-recover",true,()=>
        {
            Click("PrimaryNavigationOnlineSelection");Click("OnlineOpenProject");Click("交付结果");
            Rc5LocateAndCopyRaw("recover");
        })?0:1;
        if(args.Length==3 && args[2]=="continue-confirmed")
        {
            var latest=Doc(work);if(!DeliveryHasConfirmedSelection(latest) || !File.Exists(P("browser.json")) || !File.Exists(P("after-confirm.json"))) throw new InvalidDataException("Original customer confirmation missing");
            if(!RunPass("continue-confirmed",true,()=>{
                VisibleName("PhotoStrip",ControlType.List);OpenUpperPhoto(UpperCard("B"));
                DeliveryCreateDarkMain();DeliveryExport("current-main",false);DeliveryWriteUi("first-after.json");DeliveryExport("first",true);
            }))return 1;
            return RunPass("reopen",true,()=>RunDelivery(true))?0:1;
        }
        if(args.Length==3 && args[2]=="manual-tail")return RunPass("manual-tail",true,ManualTail)?0:1;
        if(args.Length is 3 or 4 && args[2] is "customer-jpeg" or "control-jpeg")
            return RunPass(args.Length == 4 ? args[3] : args[2],true,()=>ExportCompositionJpeg(args[2]=="customer-jpeg")) ? 0 : 1;
        if(args.Length != 2 || File.Exists(P("fresh-launch.json")))
            throw new InvalidDataException("Fresh replay requires a new case and exactly two arguments.");
        var owner=Environment.GetEnvironmentVariable("PIXELTART_SELECTION_OWNER_KEY");
        if(owner is not null){File.WriteAllBytes(P("private/service-owner.dpapi"),ProtectedData.Protect(System.Text.Encoding.UTF8.GetBytes(owner),null,DataProtectionScope.CurrentUser));var endpoint=new Uri(Environment.GetEnvironmentVariable("PIXELTART_SELECTION_ENDPOINT")!);Write("private/service-profile.json",new{schemaVersion=1,port=endpoint.Port,instanceId=File.ReadAllText(P("service-state/service-instance.id")).Trim()});}
        var setup=Environment.GetEnvironmentVariable("SONY_FLOW_PHASE")??"full";
        if(!RunPass("fresh",false,StartFresh))return 1;
        RunMiddle();
        if (setup is "selection" or "delivery") return SelectionPass(setup == "delivery");
        if(File.Exists(P("blocked-raw.json")) || setup=="fresh")return 0;
        if(!RunPass("grade",true,()=>{EditReopened();if(setup=="full")RunDelivery(false);
            if(setup=="prepare"){Mark("prepare two selected ARWs for customer");InvokeVisibleId("PhotoSendOnlineSelection",ControlType.Button);Wait(e=>Name(e,"OnlineUploadProxies")&&!e.Current.IsOffscreen,"real two-photo customer preparation",110);Inventory("prepared-ui.json");}} ))return 1;
        if(setup!="full")return 0;
        return RunPass("reopen",true,()=>RunDelivery(true))?0:1;
    }
    static bool RunPass(string label,bool resume,Action actions)
    {
        var start=new ProcessStartInfo(executable){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(executable)!};
        start.Environment["PIXEL_TART_ISOLATED_RUNTIME"]="1";start.Environment["PIXEL_TART_ISOLATED_RUNTIME_ROOT"]=P("runtime");start.Environment["LOCALAPPDATA"]=P("runtime-local");start.Environment["TMP"]=start.Environment["TEMP"]=P("runtime-temp");
        start.Environment["ARCH_CAPTURE_ROOT"]=root;
        start.Environment["DOTNET_STARTUP_HOOKS"]=string.Join(Path.PathSeparator,new[]{Environment.GetEnvironmentVariable("SONY_OBSERVER"),Environment.GetEnvironmentVariable("GJ_RC5_CAPTURE_HOOK")}.Where(s=>!string.IsNullOrWhiteSpace(s)));start.Environment["KITAO_SPLIT_OBSERVATION"]=root;
        if(MemoryProfile)Mark(resume?$"reopen {label} process":$"cold {label} process");
        if(File.Exists(P("snap-request.txt")))File.Delete(P("snap-request.txt"));
        if(resume){var id=Doc(work).GetProperty("workflowProjectId").GetGuid();start.ArgumentList.Add("--workflow-project="+id);start.ArgumentList.Add("--studio-resume="+work);}
        app=Process.Start(start)!;var child=app;var g=new Thread(()=>Guard(label,child));g.Start();
        Write(label+"-launch.json",new {child.Id,creationUtc=child.StartTime.ToUniversalTime(),version=FileVersionInfo.GetVersionInfo(executable).ProductVersion, sourceRoot=P("sources"), resume,projectFile=resume?work:null});
        try{actions();MemoryMark("close ordinary window");Press("关闭窗口");if(!app.WaitForExit(22000)||app.ExitCode!=0)throw new IOException("normal close failed");return true;}
        catch(Exception ex){Log(ex.ToString());try{Inventory(label+"-failure-ui.json");}catch{}return false;}
        finally{if(!child.HasExited){child.CloseMainWindow();if(!child.WaitForExit(4000)&&!child.HasExited)child.Kill();}g.Join();child.Dispose();}
    }
}
