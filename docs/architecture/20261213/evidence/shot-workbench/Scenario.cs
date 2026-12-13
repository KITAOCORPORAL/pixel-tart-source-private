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
    static void DifferentImage()
    {
        var pixels=new byte[640*480*3];for(var y=0;y<480;y++)for(var x=0;x<640;x++){var i=(y*640+x)*3;pixels[i]=(byte)(255-x*255/639);pixels[i+1]=32;pixels[i+2]=(byte)(y*255/479);}
        var bitmap=BitmapSource.Create(640,480,96,96,PixelFormats.Rgb24,null,pixels,640*3);var enc=new JpegBitmapEncoder{QualityLevel=90};enc.Frames.Add(BitmapFrame.Create(bitmap));using var f=File.Create(P("sources/SHOT_B.jpg"));enc.Save(f);
    }
    [STAThread] static int Main(string[] args)
    {
        if(args.Length is not(2 or 3))return 2;root=Path.GetFullPath(args[0]);exe=Path.GetFullPath(args[1]);var cleanup=args.Length==3&&args[2] is "cleanup" or "resume";var resume=args.Length==3&&args[2]=="resume";if(Directory.Exists(root)&&!cleanup)return 5;if(!cleanup)Directory.CreateDirectory(root);
        desktop=GetThreadDesktop(GetCurrentThreadId());var b=new StringBuilder(256);GetUserObjectInformation(desktop,2,b,512,out _);
        if(!b.ToString().StartsWith("KitaoQA_")||b.ToString()!=Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")||!DesktopFlag(desktop,6,out var input,4,out _)||input!=0)return 4;
        if(cleanup){
            using var receipt=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(P("launch.private.json")));var r=receipt.RootElement;
            app=Process.GetProcessById(r.GetProperty("Id").GetInt32());
            if(app.StartTime.ToUniversalTime()!=r.GetProperty("createdUtc").GetDateTime()||Path.GetFullPath(app.MainModule!.FileName)!=exe||
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(exe)))!=r.GetProperty("sha256").GetString())return 6;
            if(resume){
                try{
                    // This continues only the same owned case after the previous
                    // async command committed; never rewrites its original stages.
                    ShotIdentityCheck(0,"before-second");
                    Inventory("resume-before-A");Capture("resume-before-A");
                    File.Copy(P("sources/ARCH_0001.jpg"),P("watch/SHOT_A.jpg"));Until(()=>Find("SHOT_A.jpg",enabled:false)!=null||Find("SHOT_A",enabled:false)!=null,"A receipt",25);Thread.Sleep(2500);Capture("resume-after-A");
                    Click("停止看守文件夹会话");Thread.Sleep(800);Click("返回当前项目策划",ControlType.Button);Click("PlanningPage0");
                    Wait("已拍素材 2 张",ControlType.Text);Write("count-visible.json",new{overviewOpened=true,visibleText="已拍素材 2 张",expectedCount=2});Inventory("resume-count");Capture("resume-count");
                    Click("关闭窗口");var ended=app.WaitForExit(20000);Write("resume-result.json",new{owned=true,receivedSecond=true,overviewVerified=true,normalClose=ended,exitCode=ended?(int?)app.ExitCode:null,forcedKill=false});return ended?0:7;
                }catch(Exception e){Inventory("resume-blocked");try{Capture("resume-blocked");}catch{}Write("resume-result.json",new{owned=true,status="BLOCKED",errorType=e.GetType().Name,forcedKill=false});return 8;}
            }
            try{
                Inventory("cleanup-before");var save=Find("保存 / 重试",ControlType.Button);if(save!=null)Click("保存 / 重试");Thread.Sleep(800);
                if(app.HasExited){Write("cleanup.json",new{owned=true,normalClose=true,exitCode=app.ExitCode,forcedKill=false});return 0;}
                if(Find("关闭窗口",ControlType.Button)!=null)Click("关闭窗口");
                if(!app.WaitForExit(2500)){
                    // This is exclusively the owned synthetic case; no photo edits
                    // were performed before a blocked shot setup. Retain JSON data.
                    if(Find("不保存",ControlType.Button)!=null)Click("不保存",ControlType.Button);
                    else if(Find("NoButton",ControlType.Button)!=null)Click("NoButton",ControlType.Button);
                }
                var closed=app.WaitForExit(15000);Write("cleanup.json",new{owned=true,normalClose=closed,exitCode=closed?(int?)app.ExitCode:null,forcedKill=false});return closed?0:7;
            }catch(Exception e){var ended=app.HasExited;Write("cleanup.json",new{owned=true,normalClose=ended,exitCode=ended?(int?)app.ExitCode:null,errorType=e.GetType().Name,forcedKill=false});return ended?0:8;}
        }
        try{
            Synthetic();DifferentImage();Start();Required("01-workbench",()=>Wait("WorkbenchRoot"));
            Required("02-project",()=>{Shortcut('N',true);Wait("添加照片来源目录",ControlType.Button);Click("4  输出交付");Set("ProjectNameInput","分镜现场验收项目");Click("1  来源与索引");Click("添加照片来源目录");FileDialog(P("sources"),true);Click("ScanButton");Thread.Sleep(1200);Shortcut('S',true);Thread.Sleep(600);});
            Required("03-calendar",()=>{Nav("WorkCalendar");Click("新建拍摄排期");Set("项目名称","分镜现场验收档期");Set("客户或模特","合成测试");Set("开始时间","10:00");Set("结束时间","11:00");Set("拍摄地点","隔离验收室");Select("关联项目","分镜现场验收项目");Click("创建或保存拍摄");Thread.Sleep(600);});
            Required("04-planning-two-shots",()=>{Nav("Planning");Click("ContextNewPlanning");Set("新策划名称","分镜现场验收策划");Select("关联已有项目","分镜现场验收项目");Click("PlanningCreateConfirm");Thread.Sleep(600);Click("PlanningPage2");Click("新建镜头");Click("新建镜头");Click("保存 / 重试");Thread.Sleep(600);});
            Required("05-booking-link",()=>{Click("关联档期",ControlType.Button);var list=Wait("可关联档期",ControlType.List);var choice=list.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem)).Cast<AutomationElement>().Single(x=>x.Current.Name=="分镜现场验收档期"||x.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.NameProperty,"分镜现场验收档期"))!=null);((SelectionItemPattern)choice.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();Click("关联",ControlType.Button);Thread.Sleep(600);});
            Required("06-library",()=>{Click("AssetLibraryNavigationButton",ControlType.Button);Click("新建素材库",ControlType.Button);Set("NewAssetLibraryNameInput","ShotQA");Click("NewAssetLibraryChooseLocationButton",ControlType.Button);FileDialog(root,true);Click("NewAssetLibraryCreateButton",ControlType.Button);Until(()=>Directory.Exists(P("ShotQA.ptlibrary")),"Isolated library missing");Thread.Sleep(1200);});
            Required("07-start-from-planning-B",()=>{Nav("Planning");Click("PlanningPage2");Click("更多策划操作",ControlType.Button);Click("开始拍摄",ControlType.MenuItem);Wait("选择看守文件夹",ControlType.Button);ShotIdentityCheck(1,"before-first");});
            Required("08-watch-receive-B",()=>{Click("选择看守文件夹",ControlType.Button);FileDialog(P("watch"),true);Click(Find("开始联机会话",ControlType.Button)!=null?"开始联机会话":"明确启动或恢复看守",ControlType.Button);Wait("● 看守文件夹会话正在运行");File.Copy(P("sources/SHOT_B.jpg"),P("watch/SHOT_B.jpg"));Until(()=>Find("SHOT_B.jpg",enabled:false)!=null||Find("SHOT_B",enabled:false)!=null,"B receipt",25);Thread.Sleep(2200);});
            Required("09-previous-shot-A",()=>{var group=Wait("拍摄参考工具组");if(group.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var exp))((ExpandCollapsePattern)exp).Expand();Click("上一个拍摄段落",ControlType.Button);ShotIdentityCheck(0,"before-second");Until(()=>Find("上一个拍摄段落",ControlType.Button,false) is{} prior&&!prior.Current.IsEnabled,"Current shot publication incomplete",20);});
            Required("10-watch-receive-A",()=>{File.Copy(P("sources/ARCH_0001.jpg"),P("watch/SHOT_A.jpg"));Until(()=>Find("SHOT_A.jpg",enabled:false)!=null||Find("SHOT_A",enabled:false)!=null,"A receipt",25);Thread.Sleep(2200);Click("停止看守文件夹会话");Thread.Sleep(600);});
            Required("11-planning-count",()=>{Click("返回当前项目策划",ControlType.Button);Click("PlanningPage0");Thread.Sleep(600);Wait("已拍素材 2 张",ControlType.Text);Write("count-visible.json",new{overviewOpened=true,visibleText="已拍素材 2 张",expectedCount=2});});
            Required("12-close",()=>{Click("关闭窗口");if(!app.WaitForExit(20000)||app.ExitCode!=0)throw new IOException("Normal close incomplete");});
            return 0;
        }catch(Exception e){Log(e.ToString());Write("FATAL.private.json",new{phase,errorType=e.GetType().Name});return 1;}
        finally{if(app!=null&&!app.HasExited){try{var save=Find("保存 / 重试",ControlType.Button);if(save!=null)Click("保存 / 重试");Thread.Sleep(600);if(!app.HasExited)app.CloseMainWindow();if(!app.WaitForExit(2500)){if(Find("NoButton",ControlType.Button)!=null)Click("NoButton",ControlType.Button);app.WaitForExit(8000);}}catch{}if(!app.HasExited)Log("Owned process retained; no forced shutdown.");}Write("exit.private.json",new{exited=app!=null&&app.HasExited,exitCode=app!=null&&app.HasExited?(int?)app.ExitCode:null});}
    }
}
