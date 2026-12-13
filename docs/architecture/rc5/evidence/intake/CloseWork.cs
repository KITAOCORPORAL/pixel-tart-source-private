using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;

internal static partial class Driver
{
    static void Required(string name,Action action){Stage(name,action);if(blocked>0)throw new IOException("Required stage blocked");}
    static string PlanPath()=>Directory.GetFiles(P("runtime/Data/ProjectPlanning"),"*.planning.json").Single();
    static string SavedBody(){using var json=JsonDocument.Parse(File.ReadAllBytes(PlanPath()));return json.RootElement.GetProperty("Document").GetProperty("CustomBody").GetString()!;}
    static bool TextContains(string text){foreach(var h in Windows())foreach(AutomationElement e in AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text)))if(!e.Current.IsOffscreen&&e.Current.Name.Contains(text))return true;return false;}
    [STAThread] static int Main(string[] args)
    {
        if(args.Length!=3)return 2;root=Path.GetFullPath(args[0]);exe=Path.GetFullPath(args[1]);var locked=args[2]=="locked";if(Directory.Exists(root))return 5;Directory.CreateDirectory(root);desktop=GetThreadDesktop(GetCurrentThreadId());var name=new StringBuilder(256);GetUserObjectInformation(desktop,2,name,512,out _);if(name.ToString()!=Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")||!name.ToString().StartsWith("KitaoQA_")||!DesktopFlag(desktop,6,out var input,4,out _)||input!=0)return 4;
        try{
            Synthetic();Start();StartWatchCloseGuard();
            Required("close-01-new-project",()=>{Shortcut('N',true);Click("4  输出交付");Set("ProjectNameInput","关闭安全隔离项目");Click("1  来源与索引");Click("添加照片来源目录");FileDialog(P("sources"),true);Click("ScanButton");Thread.Sleep(800);Shortcut('S',true);Thread.Sleep(500);Nav("Planning");Click("ContextNewPlanning");Set("新策划名称","关闭安全隔离策划");Select("关联已有项目","关闭安全隔离项目");Click("PlanningCreateConfirm");Thread.Sleep(600);Click("PlanningPage14");Wait("PlanningEditorDocumentCustomBody",ControlType.Edit);});
            var expected=locked?"锁定保存失败后继续编辑并成功重试":"IMMEDIATE_CLOSE_DRAFT_450MS";
            if(!locked){
                Required("close-02-edit-and-immediate-close",()=>{var editor=Wait("PlanningEditorDocumentCustomBody",ControlType.Edit);((ValuePattern)editor.GetCurrentPattern(ValuePattern.Pattern)).SetValue("");editor.SetFocus();Thread.Sleep(250);var h=Windows().Single(w=>AutomationElement.FromHandle(w).FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"SidebarSettingsButton"))!=null);var thread=GetWindowThreadProcessId(h,out var pid);if(pid!=app.Id||GetThreadDesktop(thread)!=desktop)throw new IOException("Unowned input target");if(!AttachThreadInput(GetCurrentThreadId(),thread,true))throw new IOException("Input attach failed");try{SetForegroundWindow(h);var watch=Stopwatch.StartNew();foreach(var c in expected)if(!PostMessage(h,0x102,c,0))throw new IOException("Character queue failed");var afterSet=watch.Elapsed.TotalMilliseconds;if(!PostMessage(h,0x10,0,0))throw new IOException("Close queue failed");var requested=watch.Elapsed.TotalMilliseconds;Write("immediate-request.json",new{inputQueuedMs=afterSet,closeQueuedMs=requested,withinAutosaveDelay=requested<450,method="Owned root WM_CHAR then WM_CLOSE in the same native message queue; ordinary product binding and OnClosing",expected});if(requested>=450)throw new IOException("Close was not queued before debounce");}finally{AttachThreadInput(GetCurrentThreadId(),thread,false);}if(!app.WaitForExit(20000)||app.ExitCode!=0)throw new IOException("Immediate normal close failed");if(SavedBody()!=expected)throw new IOException("Immediate close lost draft");});
            }else{
                Required("close-02-locked-save-refuses-close",()=>{var path=PlanPath();var old=File.ReadAllBytes(path);using(var hold=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){Set("PlanningEditorDocumentCustomBody","锁定时第一份未保存输入");Click("关闭窗口");Until(()=>TextContains("保存失败"),"Save failure indication",15);if(app.HasExited)throw new IOException("Exited despite save failure");var editor=Wait("PlanningEditorDocumentCustomBody",ControlType.Edit);if(((ValuePattern)editor.GetCurrentPattern(ValuePattern.Pattern)).Current.Value!="锁定时第一份未保存输入")throw new IOException("Draft lost after close failure");Set("PlanningEditorDocumentCustomBody",expected);if(!old.SequenceEqual(File.ReadAllBytes(path)))throw new IOException("Locked target changed");Write("locked-preserved.json",new{closeRefused=true,continuedEditing=true,savedBytesUnchanged=true,draftFileExists=File.Exists(path+".draft"),expected});Capture("locked-close-retained");}Click("保存 / 重试");Until(()=>SavedBody()==expected,"Retry save did not persist");Click("关闭窗口");if(!app.WaitForExit(20000)||app.ExitCode!=0)throw new IOException("Retry normal close failed");});
            }
            File.Move(P("launch.private.json"),P("first-launch.private.json"));
            Required("close-03-normal-reopen-content",()=>{Start();Nav("Planning");Wait("PlanningPage14");Click("PlanningPage14");var box=(ValuePattern)Wait("PlanningEditorDocumentCustomBody",ControlType.Edit).GetCurrentPattern(ValuePattern.Pattern);if(box.Current.Value!=expected)throw new IOException("Reopened UI differs");Capture("reopened-planning-content");Write("reopened-content.json",new{uiValueMatches=true,savedValueMatches=SavedBody()==expected,expected});});
            Required("close-04-second-normal-close",()=>{Click("关闭窗口");if(!app.WaitForExit(20000)||app.ExitCode!=0)throw new IOException("Reopened close failed");});return 0;
        }catch(Exception error){Log(error.ToString());Write("close-work-failed.json",new{phase,errorType=error.GetType().Name});return 1;}
        finally{if(app!=null&&!app.HasExited){try{app.CloseMainWindow();app.WaitForExit(15000);}catch{}if(!app.HasExited)Log("Owned close-work process retained; no force.");}Write("exit.private.json",new{exited=app!=null&&app.HasExited,exitCode=app!=null&&app.HasExited?(int?)app.ExitCode:null});}
    }
}
