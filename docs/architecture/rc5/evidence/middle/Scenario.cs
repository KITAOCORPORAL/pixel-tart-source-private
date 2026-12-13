using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static partial class Driver
{
    [System.Runtime.InteropServices.DllImport("user32")]static extern bool ScreenToClient(nint h,ref NativePoint point);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]struct NativePoint{public int X,Y;}
    static void NativeTap(double x,double y,bool twice=false)
    {
        var h=Windows().Single(w=>AutomationElement.FromHandle(w).FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"SidebarSettingsButton"))!=null);
        var tid=GetWindowThreadProcessId(h,out var pid);if(pid!=app.Id||GetThreadDesktop(tid)!=desktop)throw new IOException("Unowned private window");
        var point=new NativePoint{X=(int)x,Y=(int)y};if(!ScreenToClient(h,ref point))throw new IOException("Client position failed");
        var lp=(nint)((point.Y<<16)|(point.X&65535));if(!AttachThreadInput(GetCurrentThreadId(),tid,true))throw new IOException("Private input attach failed");
        try{SetForegroundWindow(h);SetFocus(h);PostMessage(h,0x200,0,lp);PostMessage(h,0x201,1,lp);PostMessage(h,0x202,0,lp);
        if(twice){PostMessage(h,0x203,1,lp);PostMessage(h,0x202,0,lp);}Thread.Sleep(400);}finally{AttachThreadInput(GetCurrentThreadId(),tid,false);}
    }
    static void NativeText(string text){Shortcut('A',true);var h=Windows().Single(w=>AutomationElement.FromHandle(w).FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"SidebarSettingsButton"))!=null);foreach(var c in text)PostMessage(h,0x102,c,0);Thread.Sleep(200);Shortcut(0x0D);Thread.Sleep(400);}
    static void Required(string name,Action action){Stage(name,action);if(blocked>0)throw new IOException("Required stage blocked; subsequent operations stopped.");}
    static void AddCommittedShot(int expected)
    {
        Click("新建镜头",ControlType.Button);
        Until(()=>
        {
            if(!Directory.Exists(P("runtime/Data/ProjectShots")))return false;
            var files=Directory.GetFiles(P("runtime/Data/ProjectShots"),"*.shots.json");
            if(files.Length!=1)return false;
            try
            {
                using var catalog=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(files[0]));
                return catalog.RootElement.GetProperty("Shots").GetArrayLength()==expected && Find("新建镜头",ControlType.Button) is not null;
            }
            catch(IOException){return false;}
        },"shot persisted and new-shot command ready "+expected,30);
        Write("middle-shot-commit-"+expected+".json",new{expectedCount=expected,commandEnabled=true,observedUtc=DateTimeOffset.UtcNow});
    }
    static void AnnotateCurrent()
    {
        var group=Wait("标记与备注工具组");if(group.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var exp))((ExpandCollapsePattern)exp).Expand();
        var rating=Find("联机照片评分")??Wait("照片评分");((RangeValuePattern)rating.GetCurrentPattern(RangeValuePattern.Pattern)).SetValue(4);
        Select("颜色标签","绿");Click("保存颜色标签",ControlType.Button);Thread.Sleep(800);
        Write("middle-annotation-action.json",new{rating=4,color="绿",source="normal-window"});
    }
    static void ReviewPanel()
    {
        Click("CaptureReviewOpen");Wait("CaptureReviewPanel");Click("CaptureReviewRefresh");
        Wait("收到 2 张　已入库 2　处理中 0　待入库 0　失败 0　未分配 0",ControlType.Text);
        Wait("CaptureReviewPhotoList",ControlType.List);
        var shots=Wait("CaptureReviewShot",ControlType.ComboBox);((ExpandCollapsePattern)shots.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
        var options=shots.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem)).Cast<AutomationElement>().ToArray();
        if(options.Length<2)throw new IOException("Review panel lacks the two persisted shot choices");
        ((SelectionItemPattern)options.Last().GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
        ((ExpandCollapsePattern)shots.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse();
        Click("CaptureReviewAssign");Thread.Sleep(600);
        var planPath=Directory.GetFiles(P("runtime/Data/ProjectPlanning"),"*.planning.json").Single();
        Until(()=>{using var doc=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(planPath));return doc.RootElement.TryGetProperty("CaptureCorrections",out var rows)&&rows.GetArrayLength()==1;},"A corrected to B");
        File.Copy(planPath,P("middle-correction-to-B.json"),false);Capture("middle-review-assigned-B");
        ((ExpandCollapsePattern)shots.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
        var currentOptions=shots.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem)).Cast<AutomationElement>().ToArray();
        ((SelectionItemPattern)currentOptions.First().GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
        ((ExpandCollapsePattern)shots.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse();
        Click("CaptureReviewAssign");Thread.Sleep(600);
        Until(()=>{using var doc=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(planPath));return doc.RootElement.TryGetProperty("CaptureCorrections",out var rows)&&rows.GetArrayLength()==2;},"A corrected back to A");
        File.Copy(planPath,P("middle-correction-back-A.json"),false);Capture("middle-review-assigned-A");
        var same=Find("CaptureReviewAssign",enabled:false);
        if(same is not null && same.Current.IsEnabled){Click("CaptureReviewAssign");Thread.Sleep(600);}
        File.Copy(planPath,P("middle-correction-same-A.json"),false);
        Click("CaptureReviewClose");
    }
    static void ShotIdentityCheck(int index,string tag)
    {
        var files=Directory.GetFiles(P("runtime/Data/ProjectShots"),"*.shots.json");if(files.Length!=1)throw new IOException("Missing shot catalog");
        using var c=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(files[0]));var shots=c.RootElement.GetProperty("Shots").EnumerateArray().OrderBy(x=>x.GetProperty("Order").GetInt32()).ToArray();
        if(shots.Length!=2||shots[0].GetProperty("ShotId").GetGuid()==shots[1].GetProperty("ShotId").GetGuid())throw new IOException("Expected two distinct persisted shots");
        var expected=shots[index].GetProperty("ShotId").GetGuid();
        var pf=Directory.GetFiles(P("runtime/Data/ProjectPlanning"),"*.planning.json");
        Until(()=>{using var plan=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(pf.Single()));return plan.RootElement.TryGetProperty("CurrentShotId",out var current)&&current.ValueKind==System.Text.Json.JsonValueKind.String&&current.GetGuid()==expected;},"Normal shot command did not persist expected identity",20);
        Write(tag+"-shot-identity.json",new{expectedShot=expected,order=index,shotA=shots[0].GetProperty("ShotId").GetGuid(),shotB=shots[1].GetProperty("ShotId").GetGuid(),createdA=shots[0].GetProperty("CreatedAt").GetString(),createdB=shots[1].GetProperty("CreatedAt").GetString()});
    }
    static void ChooseShot(int index,string name)
    {
        var grid=Wait("PlanningEditableShotTable",ControlType.DataGrid);
        var rect=grid.Current.BoundingRectangle;if(rect.Width<500||rect.Height<150)throw new IOException("Shot grid not visible");
        // The production automation peer reports zero data rows despite a rendered
        // editable table. Normal mouse double-click edits its Name column instead.
        var h=Windows().Single(w=>AutomationElement.FromHandle(w).FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"SidebarSettingsButton"))!=null);
        var tid=GetWindowThreadProcessId(h,out var pid);if(pid!=app.Id||GetThreadDesktop(tid)!=desktop||!AttachThreadInput(GetCurrentThreadId(),tid,true))throw new IOException("Unowned grid input");
        try{SetForegroundWindow(h);SetFocus(h);grid.SetFocus();}finally{AttachThreadInput(GetCurrentThreadId(),tid,false);}
        Shortcut(0x24,true);for(var r=0;r<index;r++)Shortcut(0x28);for(var c=0;c<3;c++)Shortcut(0x27);Shortcut(0x71);NativeText(name);Click("保存 / 重试");Thread.Sleep(600);
        // Read-only persistence attestation rejects an ineffective posted edit.
        var files=Directory.GetFiles(P("runtime/Data/ProjectShots"),"*.shots.json");if(files.Length!=1)throw new IOException("Missing shot catalog");
        using var catalog=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(files[0]));
        if(!catalog.RootElement.GetProperty("Shots").EnumerateArray().Any(s=>s.GetProperty("Order").GetInt32()==index&&s.GetProperty("Name").GetString()==name))throw new IOException("Native shot edit did not commit");
    }
    [STAThread] static int Main(string[] args)
    {
        if(args.Length is not(2 or 3))return 2;root=Path.GetFullPath(args[0]);exe=Path.GetFullPath(args[1]);
        if(args.Length==3 && args[2]=="owned-cleanup")
        {
            using var launch=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(P("middle-launch.private.json")));var receipt=launch.RootElement;
            app=Process.GetProcessById(receipt.GetProperty("Id").GetInt32());
            if(app.StartTime.ToUniversalTime()!=receipt.GetProperty("createdUtc").GetDateTime()||Path.GetFullPath(app.MainModule!.FileName)!=exe||Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(exe)))!=receipt.GetProperty("sha256").GetString())return 6;
            desktop=GetThreadDesktop(GetCurrentThreadId());
            var actual=new StringBuilder(256);GetUserObjectInformation(desktop,2,actual,512,out _);
            if(!actual.ToString().StartsWith("KitaoQA_")||!DesktopFlag(desktop,6,out var active,4,out _)||active!=0)return 4;
            try
            {
                if(Find("停止看守文件夹会话") is not null){Click("停止看守文件夹会话");Thread.Sleep(800);}
                if(!app.HasExited)Click("关闭窗口");
            }
            catch(Exception error) when(error is ElementNotAvailableException or System.Runtime.InteropServices.COMException)
            {if(!app.HasExited)throw;}
            var closed=app.WaitForExit(20000);
            Write("middle-cleanup.json",new{owned=true,normalClose=closed,exitCode=closed?(int?)app.ExitCode:null,forcedKill=false});return closed?0:7;
        }
        if(!File.Exists(P("rc5-fresh-ready.json")) || File.Exists(P("middle-launch.private.json")))return 5;
        Directory.CreateDirectory(P("watch"));
        desktop=GetThreadDesktop(GetCurrentThreadId());var b=new StringBuilder(256);GetUserObjectInformation(desktop,2,b,512,out _);
        if(!b.ToString().StartsWith("KitaoQA_")||b.ToString()!=Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")||!DesktopFlag(desktop,6,out var input,4,out _)||input!=0)return 4;
        try{
            Start();StartWatchCloseGuard();Required("middle-01-workbench",()=>Wait("关闭窗口"));            Required("middle-03-calendar",()=>{Nav("WorkCalendar");Click("新建拍摄排期");Set("项目名称","RC5同项目拍摄档期");Set("客户或模特","合成测试");Set("开始时间","10:00");Set("结束时间","11:00");Set("拍摄地点","隔离验收室");Select("关联项目","索尼 RAW 普通入口实拍交付");Click("创建或保存拍摄");Thread.Sleep(600);});
            Required("middle-04-planning-two-shots",()=>{Nav("Planning");Click("ContextNewPlanning");Set("新策划名称","RC5同项目拍摄策划");Select("关联已有项目","索尼 RAW 普通入口实拍交付");Click("PlanningCreateConfirm");Thread.Sleep(600);Click("PlanningPage2");AddCommittedShot(1);AddCommittedShot(2);Click("保存 / 重试");Thread.Sleep(600);});
            Required("middle-05-booking-link",()=>{Click("关联档期",ControlType.Button);var list=Wait("可关联档期",ControlType.List);var choice=list.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem)).Cast<AutomationElement>().Single(x=>x.Current.Name=="RC5同项目拍摄档期"||x.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.NameProperty,"RC5同项目拍摄档期"))!=null);((SelectionItemPattern)choice.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();Click("关联",ControlType.Button);Thread.Sleep(600);});
            Required("middle-06-library",()=>{Click("AssetLibraryNavigationButton",ControlType.Button);Click("新建素材库",ControlType.Button);Set("NewAssetLibraryNameInput","MiddleShotQA");Click("NewAssetLibraryChooseLocationButton",ControlType.Button);FileDialog(root,true);Click("NewAssetLibraryCreateButton",ControlType.Button);Until(()=>Directory.Exists(P("MiddleShotQA.ptlibrary")),"Isolated library missing");Thread.Sleep(1200);});
            Required("middle-07-start-from-planning-B",()=>{Nav("Planning");Click("PlanningPage2");Click("更多策划操作",ControlType.Button);Click("开始拍摄",ControlType.MenuItem);Wait("选择看守文件夹",ControlType.Button);ShotIdentityCheck(1,"before-first");});
            Required("middle-08-watch-receive-B",()=>{Click("选择看守文件夹",ControlType.Button);FileDialog(P("watch"),true);Click(Find("开始联机会话",ControlType.Button)!=null?"开始联机会话":"明确启动或恢复看守",ControlType.Button);Wait("● 看守文件夹会话正在运行");File.Copy(P("sources/B/FRAME.ARW"),P("watch/SHOT_B.ARW"),false);Until(()=>Find("SHOT_B.ARW",enabled:false)!=null||Find("SHOT_B",enabled:false)!=null,"B receipt",25);Thread.Sleep(4000);AnnotateCurrent();});
            Required("middle-09-previous-shot-A",()=>{var group=Wait("拍摄参考工具组");if(group.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var exp))((ExpandCollapsePattern)exp).Expand();Click("上一个拍摄段落",ControlType.Button);ShotIdentityCheck(0,"before-second");Until(()=>Find("上一个拍摄段落",ControlType.Button,false) is{} prior&&!prior.Current.IsEnabled,"Current shot publication incomplete",20);});
            Required("middle-10-watch-receive-A",()=>{File.Copy(P("sources/A/FRAME.ARW"),P("watch/SHOT_A.ARW"),false);Until(()=>Find("SHOT_A.ARW",enabled:false)!=null||Find("SHOT_A",enabled:false)!=null,"A receipt",25);Thread.Sleep(4000);Click("停止看守文件夹会话");Thread.Sleep(600);});
            Required("middle-11-planning-count",()=>{Click("返回当前项目策划",ControlType.Button);Click("PlanningPage0");Thread.Sleep(600);Wait("已拍素材 2 张",ControlType.Text);Write("count-visible.json",new{overviewOpened=true,visibleText="已拍素材 2 张",expectedCount=2});});
            if(Environment.GetEnvironmentVariable("GJ_RC5_REVIEW_PANEL")=="1")Required("middle-11b-review-panel",ReviewPanel);
            Required("middle-12-close",()=>{Click("关闭窗口");if(!app.WaitForExit(20000)||app.ExitCode!=0)throw new IOException("Normal close incomplete");
                if(middleMemoryThread is null || !middleMemoryThread.Join(5000) || !File.Exists(P("middle-memory-result.json")))
                    throw new IOException("Original middle sampling thread did not finish its receipt");});
            Write("rc5-shots-done.json",new{status="PASS",projectName="索尼 RAW 普通入口实拍交付",forcedKill=false});return 0;
        }catch(Exception e){Log(e.ToString());Write("rc5-shots-failed.json",new{phase,errorType=e.GetType().Name});return 1;}
        finally{if(app!=null&&!app.HasExited){try{app.CloseMainWindow();app.WaitForExit(15000);}catch{}if(!app.HasExited)Log("Owned middle process retained; no forced shutdown.");}Write("middle-exit.private.json",new{exited=app!=null&&app.HasExited,exitCode=app!=null&&app.HasExited?(int?)app.ExitCode:null});}
    }
}
