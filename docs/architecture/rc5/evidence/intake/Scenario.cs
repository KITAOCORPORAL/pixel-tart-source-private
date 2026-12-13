using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;

internal static partial class Driver
{
    static void Required(string name,Action action){Stage(name,action);if(blocked>0)throw new IOException("Required stage blocked; subsequent operations stopped.");}
    static void Summary(string expected){Click("CaptureReviewRefresh");Until(()=>Find("CaptureReviewCounts",enabled:false)?.Current.Name==expected,"Review count "+expected,20);}
    static void Panel(){Click("CaptureReviewOpen");Wait("CaptureReviewPanel");}
    static void DisabledRetry(){var retry=Find("CaptureReviewRetry",enabled:false)??throw new IOException("Retry control missing");if(retry.Current.IsEnabled)throw new IOException("Retry unexpectedly enabled");}
    static int WatchCloseReopen()
    {
        Required("watch-03-close-while-running",()=>{Click("CaptureReviewClose");Wait("● 看守文件夹会话正在运行");var watch=Stopwatch.StartNew();Click("关闭窗口");if(!app.WaitForExit(30000)||app.ExitCode!=0)throw new IOException("Close while watching incomplete");Write("watch-close.json",new{normalCloseMs=watch.Elapsed.TotalMilliseconds,exitCode=app.ExitCode,stopCommandInvoked=false,forcedKill=false});});
        File.Move(P("launch.private.json"),P("first-launch.private.json"));
        Required("watch-04-reopen-existing-isolated-project",()=>{Start();Panel();Select("核验摄影项目","收片异常隔离项目");Summary("收到 1 张　已入库 0　处理中 0　待入库 1　失败 0　未分配 1");DisabledRetry();Capture("watch-reopened-pending");Click("CaptureReviewClose");});
        Required("watch-05-second-normal-close",()=>{Click("关闭窗口");if(!app.WaitForExit(20000)||app.ExitCode!=0)throw new IOException("Reopened normal close incomplete");});
        Write("watch-reopen-done.json",new{status="PASS",ordinaryWindow=true,normalCloseDuringWatch=true,reopenedPersistedReceipt=true,forcedKill=false});return 0;
    }
    [STAThread] static int Main(string[] args)
    {
        if(args.Length is not(2 or 3))return 2;root=Path.GetFullPath(args[0]);exe=Path.GetFullPath(args[1]);
        if(args.Length==3&&(args[2]=="cleanup"||args[2]=="retry-repair")){
            using var receipt=JsonDocument.Parse(File.ReadAllBytes(P("launch.private.json")));var launch=receipt.RootElement;app=Process.GetProcessById(launch.GetProperty("Id").GetInt32());
            if(app.StartTime.ToUniversalTime()!=launch.GetProperty("createdUtc").GetDateTime()||Path.GetFullPath(app.MainModule!.FileName)!=exe||Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(exe)))!=launch.GetProperty("sha256").GetString())return 6;
            desktop=GetThreadDesktop(GetCurrentThreadId());var name=new StringBuilder(256);GetUserObjectInformation(desktop,2,name,512,out _);if(name.ToString()!=Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")||!name.ToString().StartsWith("KitaoQA_")||!DesktopFlag(desktop,6,out var active,4,out _)||active!=0)return 4;
            if(args[2]=="retry-repair")return FinishRepairedRetry();
            foreach(var dialog in Windows().Where(h=>Cls(h)=="#32770").ToArray())PostMessage(dialog,0x10,0,0);
            Thread.Sleep(500);
            Click("关闭窗口");var closed=app.WaitForExit(20000);Write("owned-cleanup.json",new{owned=true,normalClose=closed,exitCode=closed?(int?)app.ExitCode:null,forcedKill=false});return closed?0:7;
        }
        if(Directory.Exists(root))return 5;Directory.CreateDirectory(root);
        desktop=GetThreadDesktop(GetCurrentThreadId());var b=new StringBuilder(256);GetUserObjectInformation(desktop,2,b,512,out _);
        if(!b.ToString().StartsWith("KitaoQA_")||b.ToString()!=Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")||!DesktopFlag(desktop,6,out var input,4,out _)||input!=0)return 4;
        try{
            Synthetic();Start();StartWatchCloseGuard();
            Required("01-new-isolated-project-no-library",()=>{Shortcut('N',true);Wait("添加照片来源目录",ControlType.Button);Click("4  输出交付");Set("ProjectNameInput","收片异常隔离项目");Click("1  来源与索引");Click("添加照片来源目录");FileDialog(P("sources"),true);Click("ScanButton");Thread.Sleep(800);Shortcut('S',true);Thread.Sleep(600);});
            if(Environment.GetEnvironmentVariable("GJ_INTAKE_DELAYED_WRITE")=="1")return DelayedWriteClose();
            Required("02-no-library-unassigned-receipt",()=>{Nav("Tether");var group=Find("文件处理工具组");if(group!=null&&group.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var exp))((ExpandCollapsePattern)exp).Expand();Select("选择联机会话关联项目","收片异常隔离项目");Click("选择看守文件夹",ControlType.Button);FileDialog(P("watch"),true);Click(Find("开始联机会话",ControlType.Button)!=null?"开始联机会话":"明确启动或恢复看守",ControlType.Button);Wait("● 看守文件夹会话正在运行");File.Copy(P("sources/ARCH_0001.jpg"),P("watch/UNASSIGNED.jpg"),false);Until(()=>Find("UNASSIGNED.jpg",enabled:false)!=null||Find("UNASSIGNED",enabled:false)!=null,"Watch receipt",25);Thread.Sleep(1500);Panel();Summary("收到 1 张　已入库 0　处理中 0　待入库 1　失败 0　未分配 1");Wait("图库离线或尚未打开",ControlType.Text);DisabledRetry();Capture("02-no-library");if(Environment.GetEnvironmentVariable("GJ_INTAKE_WATCH_CLOSE")!="1"){Click("CaptureReviewClose");Click("停止看守文件夹会话");Thread.Sleep(600);}});
            if(Environment.GetEnvironmentVariable("GJ_INTAKE_WATCH_CLOSE")=="1")return WatchCloseReopen();
            Required("03-open-new-library-retry-one",()=>{Click("AssetLibraryNavigationButton",ControlType.Button);Click("新建素材库",ControlType.Button);Set("NewAssetLibraryNameInput","IntakeQA");Click("NewAssetLibraryChooseLocationButton",ControlType.Button);FileDialog(root,true);Click("NewAssetLibraryCreateButton",ControlType.Button);Until(()=>Directory.Exists(P("IntakeQA.ptlibrary")),"New library missing");Thread.Sleep(1000);Panel();Summary("收到 1 张　已入库 0　处理中 0　待入库 1　失败 0　未分配 1");Click("CaptureReviewRetry");Summary("收到 1 张　已入库 1　处理中 0　待入库 0　失败 0　未分配 1");DisabledRetry();Capture("03-retry-filed");Click("CaptureReviewClose");});
            Required("04-add-shot-and-manual-assign",()=>{Nav("Planning");Click("ContextNewPlanning");Set("新策划名称","收片后补分镜");Select("关联已有项目","收片异常隔离项目");Click("PlanningCreateConfirm");Thread.Sleep(500);Click("PlanningPage2");Click("新建镜头");Click("保存 / 重试");Thread.Sleep(600);Panel();Summary("收到 1 张　已入库 1　处理中 0　待入库 0　失败 0　未分配 1");var shots=Wait("CaptureReviewShot",ControlType.ComboBox);((ExpandCollapsePattern)shots.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();var choice=shots.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem)).Cast<AutomationElement>().Single();((SelectionItemPattern)choice.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();((ExpandCollapsePattern)shots.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse();Click("CaptureReviewAssign");Summary("收到 1 张　已入库 1　处理中 0　待入库 0　失败 0　未分配 0");DisabledRetry();Click("CaptureReviewRefresh");Thread.Sleep(500);Capture("04-manual-assigned");Click("CaptureReviewClose");});
            Required("05-normal-close",()=>{Click("关闭窗口");if(!app.WaitForExit(20000)||app.ExitCode!=0)throw new IOException("Normal close incomplete");});
            Write("intake-done.json",new{status="PASS",ordinaryWindow=true,nonInputDesktop=true,syntheticOriginalCount=1,forcedKill=false});return 0;
        }catch(Exception e){Log(e.ToString());Write("intake-failed.json",new{phase,errorType=e.GetType().Name});return 1;}
        finally{if(app!=null&&!app.HasExited){try{app.CloseMainWindow();app.WaitForExit(15000);}catch{}if(!app.HasExited)Log("Owned intake process retained; no forced shutdown.");}Write("exit.private.json",new{exited=app!=null&&app.HasExited,exitCode=app!=null&&app.HasExited?(int?)app.ExitCode:null});}
    }
}
