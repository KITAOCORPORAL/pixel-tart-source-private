using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Automation;

internal static partial class Driver
{
    static void Gate(string phaseName,string expectedUi)
    {
        Until(()=>Wait("OnlineOperationStatus").Current.Name.Contains(expectedUi),"Expected operation status",40);
        Write(phaseName+"-native.json",new{uploadEnabled=Wait("OnlineUploadProxies",ControlType.Button).Current.IsEnabled,
            expectedStatusVisible=true});
        Until(()=>File.Exists(P(phaseName+"-verified.json")),"Independent persisted state check",45);
    }
    [STAThread] static int Main(string[] args)
    {
        if(args.Length!=2)return 2;root=Path.GetFullPath(args[0]);exe=Path.GetFullPath(args[1]);
        if(Directory.Exists(root))return 5;Directory.CreateDirectory(root);desktop=GetThreadDesktop(GetCurrentThreadId());
        var b=new StringBuilder(256);GetUserObjectInformation(desktop,2,b,512,out _);
        if(!b.ToString().StartsWith("KitaoQA_")||b.ToString()!=Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")||!DesktopFlag(desktop,6,out var input,4,out _)||input!=0)return 4;
        try
        {
            Synthetic();Start();Stage("01-workbench",()=>Wait("WorkbenchRoot"));
            Stage("02-create-import",()=>{
                Nav("OnlineSelection");Click("OnlineCreateProject",ControlType.Button);Set("OnlineProjectName","RC3隔离上传重试");
                Set("OnlineClientName","合成测试");Set("OnlineTargetCount","1");Click("OnlineCreateImport",ControlType.Button);
                FileDialog(Path.GetFullPath(P("sources/ARCH_0001.jpg")),false);Until(()=>Find("ARCH_0001.jpg",enabled:false)!=null,"Imported synthetic image",35);
                Until(()=>Find("OnlineUploadSummary")?.Current.Name.Contains("本地代理 1 张") is true,"Local proxy ready",35);
                Write("import-native.json",new{ready=true});Until(()=>File.Exists(P("import-verified.json")),"Import verification",40);
            });
            Stage("03-first-upload-fails",()=>{if(blocked!=0)throw new IOException("Prior stage blocked");Click("OnlineUploadProxies",ControlType.Button);Gate("failed","上传未全部确认");});
            Stage("04-normal-button-retry",()=>{if(blocked!=0)throw new IOException("Prior stage blocked");Click("OnlineUploadProxies",ControlType.Button);Gate("retried","服务已确认上传");});
            Stage("05-repeat-idempotent",()=>{if(blocked!=0)throw new IOException("Prior stage blocked");Click("OnlineUploadProxies",ControlType.Button);Gate("repeat","服务已确认上传");});
            Stage("06-normal-close",()=>{Click("关闭窗口",ControlType.Button);if(!app.WaitForExit(30000)||app.ExitCode!=0)throw new IOException("Owned normal exit not observed");});
            Write("exit.private.json",new{app.Id,exited=app.HasExited,exitCode=app.HasExited?(int?)app.ExitCode:null});
            for(int i=0;i<30&&!File.Exists(P("memory-result.json"));i++)Thread.Sleep(100);
            return blocked==0?0:3;
        }
        catch(Exception error){Write("fatal-private.json",new{type=error.GetType().Name});return 1;}
        finally{if(app is not null&&!app.HasExited){try{app.CloseMainWindow();app.WaitForExit(10000);}catch{} }}
    }
}
