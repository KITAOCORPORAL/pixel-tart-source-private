using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Automation;

internal static partial class Driver
{
    [StructLayout(LayoutKind.Sequential)] struct BasicLimits
    {
        public long PerProcessUserTime, PerJobUserTime;
        public uint Flags;
        public nuint MinimumWorkingSet, MaximumWorkingSet;
        public uint ActiveProcesses;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
    }
    [StructLayout(LayoutKind.Sequential)] struct IoCounters { public ulong A,B,C,D,E,F; }
    [StructLayout(LayoutKind.Sequential)] struct ExtendedLimits
    {
        public BasicLimits Basic; public IoCounters Io;
        public nuint ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }
    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)] static extern nint CreateJobObject(nint attributes,string? name);
    [DllImport("kernel32",SetLastError=true)] static extern bool SetInformationJobObject(nint job,int info,ref ExtendedLimits limits,uint size);
    [DllImport("kernel32",SetLastError=true)] static extern bool AssignProcessToJobObject(nint job,nint process);
    // Deliberately no JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE and no TerminateProcess.
    static nint memoryJob;
    static void StartWatchCloseGuard()
    {
        memoryJob=CreateJobObject(0,null);
        var limits=new ExtendedLimits{Basic=new BasicLimits{Flags=0x100},ProcessMemory=(nuint)(2UL*1024*1024*1024)};
        if(memoryJob==0||!SetInformationJobObject(memoryJob,9,ref limits,(uint)Marshal.SizeOf<ExtendedLimits>())||!AssignProcessToJobObject(memoryJob,app.Handle))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),"Cannot establish owned 2 GiB allocation limit");
        Write("memory-guard.json",new{limitBytes=2UL*1024*1024*1024,hardAllocationLimit=true,killOnClose=false,forcedKill=false});
        new Thread(()=>{
            long peakPrivate=0,peakWorking=0;int samples=0;double cpu=0;bool warning=false;
            try{
                while(!app.HasExited){app.Refresh();peakPrivate=Math.Max(peakPrivate,app.PrivateMemorySize64);peakWorking=Math.Max(peakWorking,app.WorkingSet64);samples++;cpu=app.TotalProcessorTime.TotalSeconds;
                    if(!warning&&peakPrivate>1900L*1024*1024){warning=true;File.WriteAllText(P("guard-warning.txt"),"Private bytes exceeded 1900 MiB; requested owned normal close.");app.CloseMainWindow();}
                    Thread.Sleep(100);}
            }catch(InvalidOperationException){}
            finally{Write("memory-result.json",new{samples,peakPrivateBytes=peakPrivate,peakWorkingSetBytes=peakWorking,cpuSeconds=cpu,warning,limitBytes=2UL*1024*1024*1024,forcedKill=false});}
        }){IsBackground=true}.Start();
    }

    static int WatchClosePass()
    {
        Stage("wc01-create-library",()=>{
            Click("AssetLibraryNavigationButton",ControlType.Button);Thread.Sleep(500);Click("新建素材库",ControlType.Button);
            Set("NewAssetLibraryNameInput","ArchiveQA");Click("NewAssetLibraryChooseLocationButton",ControlType.Button);FileDialog(root,true);
            Click("NewAssetLibraryCreateButton",ControlType.Button);Until(()=>Directory.Exists(P("ArchiveQA.ptlibrary")),"Isolated library missing");Thread.Sleep(1500);
        });
        Stage("wc02-start-watch",()=>{
            Nav("Tether");var group=Find("文件处理工具组");if(group!=null&&group.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var exp))((ExpandCollapsePattern)exp).Expand();
            Select("选择联机会话关联项目","架构验收合成项目");Click("选择看守文件夹",ControlType.Button);FileDialog(P("watch"),true);
            Click(Find("开始联机会话",ControlType.Button)!=null?"开始联机会话":"明确启动或恢复看守",ControlType.Button);Wait("● 看守文件夹会话正在运行");
        });
        Stage("wc03-receive-without-stop",()=>{
            File.Copy(P("sources/ARCH_0001.jpg"),P("watch/ARCH_0002.jpg"),false);
            Until(()=>Find("ARCH_0002.jpg",enabled:false)!=null||Find("ARCH_0002",enabled:false)!=null,"Watch receipt",25);
            Wait("● 看守文件夹会话正在运行");Capture("wc-running-before-close");
            Write("before-close.private.json",new{app.Id,runningIndicatorVisible=true,stopCommandInvoked=false,
                sourceSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(P("sources/ARCH_0001.jpg"))))});
            Until(()=>File.Exists(P("before-close-verified.json")),"Independent read-only verification",45);
        });
        Stage("wc04-normal-close-while-watching",()=>{
            if(blocked!=0)throw new IOException("Prior watch preparation failed");
            Wait("● 看守文件夹会话正在运行");var timer=Stopwatch.StartNew();Click("关闭窗口",ControlType.Button);
            if(!app.WaitForExit(30000))throw new TimeoutException("Owned process retained; normal close did not finish");
            if(app.ExitCode!=0)throw new IOException("Unexpected exit code");
            Write("close-result.json",new{exitCode=app.ExitCode,normalCloseMs=timer.Elapsed.TotalMilliseconds,stopCommandInvoked=false,forcedKill=false});
        });
        Write("exit.private.json",new{app.Id,exited=app.HasExited,exitCode=app.HasExited?(int?)app.ExitCode:null});
        // Let the read-only resource monitor finish writing its final sample.
        for(int i=0;i<30&&!File.Exists(P("memory-result.json"));i++)Thread.Sleep(100);
        return blocked==0?0:3;
    }
}
