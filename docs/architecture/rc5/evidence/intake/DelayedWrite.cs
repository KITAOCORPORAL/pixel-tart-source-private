using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Automation;

internal static partial class Driver
{
    static int FinishRepairedRetry()
    {
        try{Click("CaptureReviewRetry");Until(()=>Find("CaptureReviewCounts",enabled:false)?.Current.Name=="收到 1 张　已入库 1　处理中 0　待入库 0　失败 0　未分配 1","Repair retry filed",60);DisabledRetry();Capture("repair-one-filed-resumed");Click("CaptureReviewClose");Click("关闭窗口");var closed=app.WaitForExit(20000);Write("repair-resumed.json",new{retryInvoked=true,filedVisible=true,normalExit=closed,exitCode=closed?(int?)app.ExitCode:null,forcedKill=false});return closed?0:7;}catch(Exception error){Log(error.ToString());Inventory("repair-resume-failure");Capture("repair-resume-failure");Write("repair-resume-failed.json",new{errorType=error.GetType().Name});return 1;}
    }
    static int DelayedWriteClose()
    {
        byte[] source=File.ReadAllBytes(P("sources/ARCH_0001.jpg"));var half=source.Length/2;var destination=P("watch/DELAYED.jpg");FileStream? writer=null;
        try{
            Required("slow-02-start-watch",()=>{Nav("Tether");var group=Find("文件处理工具组");if(group!=null&&group.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var exp))((ExpandCollapsePattern)exp).Expand();Select("选择联机会话关联项目","收片异常隔离项目");Click("选择看守文件夹");FileDialog(P("watch"),true);Click(Find("开始联机会话",ControlType.Button)!=null?"开始联机会话":"明确启动或恢复看守",ControlType.Button);Wait("● 看守文件夹会话正在运行");});
            Required("slow-03-partial-write-observed-processing",()=>{writer=new FileStream(destination,FileMode.CreateNew,FileAccess.Write,FileShare.Read);for(int offset=0;offset<half;){var count=Math.Min(1024,half-offset);writer.Write(source,offset,count);writer.Flush(true);offset+=count;Thread.Sleep(150);}Panel();Summary("收到 1 张　已入库 0　处理中 1　待入库 0　失败 0　未分配 1");Write("slow-before-close.json",new{sourceBytes=source.Length,currentBytes=new FileInfo(destination).Length,writerStillOpen=true,visibleProcessing=1,visibleFiled=0,utc=DateTimeOffset.UtcNow});Capture("slow-processing-before-close");Click("CaptureReviewClose");});
            Required("slow-04-normal-close-before-write-completes",()=>{Wait("● 看守文件夹会话正在运行");var watch=Stopwatch.StartNew();Click("关闭窗口");if(!app.WaitForExit(30000)||app.ExitCode!=0)throw new IOException("Normal close while probing incomplete");Write("slow-close.json",new{normalCloseMs=watch.Elapsed.TotalMilliseconds,exitCode=app.ExitCode,writerStillOpen=true,partialBytes=new FileInfo(destination).Length,stopCommandInvoked=false,forcedKill=false});});
            writer!.Write(source,half,source.Length-half);writer.Flush(true);writer.Dispose();writer=null;
            if(!source.SequenceEqual(File.ReadAllBytes(destination)))throw new IOException("Completed source bytes differ");
            Write("slow-write-completed.json",new{bytes=source.Length,sourceSha256=Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant(),writtenSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(destination))).ToLowerInvariant(),completedAfterProductExit=true});
            File.Move(P("launch.private.json"),P("first-launch.private.json"));
            Required("slow-05-reopen-review-unstable-receipt",()=>{Start();Panel();Select("核验摄影项目","收片异常隔离项目");Summary("收到 1 张　已入库 0　处理中 0　待入库 0　失败 1　未分配 1");DisabledRetry();Capture("slow-reopen-old-receipt");Click("CaptureReviewClose");});
            if(Environment.GetEnvironmentVariable("GJ_INTAKE_RECOVER_INTERRUPTED")=="1"){
                Required("repair-06-recheck-same-receipt",()=>{Panel();Click("CaptureReviewRecheck");Summary("收到 1 张　已入库 0　处理中 0　待入库 1　失败 0　未分配 1");DisabledRetry();Capture("repair-rechecked-waiting");Click("CaptureReviewClose");});
                Required("repair-07-new-library-single-retry",()=>{Click("AssetLibraryNavigationButton");Click("新建素材库",ControlType.Button);Set("NewAssetLibraryNameInput","IntakeQA");Click("NewAssetLibraryChooseLocationButton");FileDialog(root,true);Click("NewAssetLibraryCreateButton");Until(()=>Directory.Exists(P("IntakeQA.ptlibrary")),"New library missing");Thread.Sleep(1200);Panel();Summary("收到 1 张　已入库 0　处理中 0　待入库 1　失败 0　未分配 1");Click("CaptureReviewRetry");Until(()=>Find("CaptureReviewCounts",enabled:false)?.Current.Name=="收到 1 张　已入库 1　处理中 0　待入库 0　失败 0　未分配 1","Repair retry filed",60);DisabledRetry();Capture("repair-one-filed");Click("CaptureReviewClose");});
                Required("repair-08-final-normal-close",()=>{Click("关闭窗口");if(!app.WaitForExit(20000)||app.ExitCode!=0)throw new IOException("Repaired normal close incomplete");});Write("repair-done.json",new{normalUi=true,rechecked=true,singleFiledVisible=true,forcedKill=false});return 0;
            }
            Required("slow-06-default-same-project-restart-does-not-repair-old-receipt",()=>{Nav("Tether");var group=Find("文件处理工具组");if(group!=null&&group.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var exp))((ExpandCollapsePattern)exp).Expand();Select("选择联机会话关联项目","收片异常隔离项目");var loaded=Find("当前看守文件夹",enabled:false);if(loaded is null)throw new IOException("Restored folder display absent");Click(Find("开始联机会话",ControlType.Button)!=null?"开始联机会话":"明确启动或恢复看守",ControlType.Button);Wait("● 看守文件夹会话正在运行");Thread.Sleep(3000);Panel();Summary("收到 1 张　已入库 0　处理中 0　待入库 0　失败 1　未分配 1");DisabledRetry();Write("slow-default-restart.json",new{visibleCounts=Find("CaptureReviewCounts",enabled:false)?.Current.Name,usedNormalDefaultStart=true,oldReceiptNotRepaired=true,singleRetryDisabled=true,importExistingAdvancedNotTested=true});Capture("slow-after-default-restart");Click("CaptureReviewClose");});
            Required("slow-07-final-normal-close",()=>{Click("关闭窗口");if(!app.WaitForExit(20000)||app.ExitCode!=0)throw new IOException("Final normal close incomplete");});return 0;
        }finally{if(writer is not null){try{writer.Write(source,half,source.Length-half);writer.Flush(true);}finally{writer.Dispose();}}}
    }
}
