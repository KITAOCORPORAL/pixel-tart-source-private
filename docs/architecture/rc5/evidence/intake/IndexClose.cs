using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;

internal static partial class Driver
{
    static void Required(string name,Action action){Stage(name,action);if(blocked>0)throw new IOException("Required stage blocked");}
    [STAThread] static int Main(string[] args)
    {
        if(args.Length!=2)return 2;root=Path.GetFullPath(args[0]);exe=Path.GetFullPath(args[1]);if(Directory.Exists(root))return 5;Directory.CreateDirectory(root);desktop=GetThreadDesktop(GetCurrentThreadId());var name=new StringBuilder(256);GetUserObjectInformation(desktop,2,name,512,out _);if(name.ToString()!=Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")||!name.ToString().StartsWith("KitaoQA_")||!DesktopFlag(desktop,6,out var input,4,out _)||input!=0)return 4;
        try{
            Synthetic();Start();StartWatchCloseGuard();
            Required("index-01-new-isolated-project",()=>{Shortcut('N',true);Click("4  输出交付");Set("ProjectNameInput","索引关闭隔离项目");Click("1  来源与索引");Click("添加照片来源目录");FileDialog(P("sources"),true);Shortcut('S',true);Thread.Sleep(500);});
            var source=File.ReadAllBytes(P("sources/ARCH_0001.jpg"));for(var i=1;i<=20000;i++)File.WriteAllBytes(P($"sources/COPY_{i:D5}.jpg"),source);
            Required("index-02-start-real-scan-and-close",()=>{Click("ScanButton");Until(()=>File.Exists(P("scan-running.json")),"Independent observer did not see running scan",15);var watch=Stopwatch.StartNew();var h=Windows().Single(w=>AutomationElement.FromHandle(w).FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"SidebarSettingsButton"))!=null);if(!PostMessage(h,0x10,0,0))throw new IOException("Close queue failed");if(!app.WaitForExit(30000)||app.ExitCode!=0)throw new IOException("Index close did not exit normally");Write("index-close.json",new{normalCloseMs=watch.Elapsed.TotalMilliseconds,exitCode=app.ExitCode,cancelButtonInvoked=false,forcedKill=false,syntheticContentCount=1,independentPathCount=20001});});return 0;
        }catch(Exception error){Log(error.ToString());Write("index-close-failed.json",new{phase,errorType=error.GetType().Name});return 1;}
        finally{if(app!=null&&!app.HasExited){try{app.CloseMainWindow();app.WaitForExit(15000);}catch{}if(!app.HasExited)Log("Owned index process retained; no force.");}Write("exit.private.json",new{exited=app!=null&&app.HasExited,exitCode=app!=null&&app.HasExited?(int?)app.ExitCode:null});}
    }
}
