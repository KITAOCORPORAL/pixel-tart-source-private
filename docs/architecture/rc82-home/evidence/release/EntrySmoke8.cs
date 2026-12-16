using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;
internal static class EntrySmoke8
{
    delegate bool Visit(nint h,nint p);
    [DllImport("user32")]static extern nint GetThreadDesktop(uint id);
    [DllImport("kernel32")]static extern uint GetCurrentThreadId();
    [DllImport("user32",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformation(nint h,int i,StringBuilder b,int n,out int used);
    [DllImport("user32",EntryPoint="GetUserObjectInformationW",ExactSpelling=true)]static extern bool DesktopFlag(nint h,int i,out int value,int n,out int used);
    [DllImport("user32")]static extern bool EnumDesktopWindows(nint d,Visit v,nint p);
    [DllImport("user32")]static extern uint GetWindowThreadProcessId(nint h,out int pid);
    [DllImport("user32")]static extern bool IsWindowVisible(nint h);
    [DllImport("kernel32",SetLastError=true)]static extern Microsoft.Win32.SafeHandles.SafeProcessHandle OpenProcess(uint access,bool inherit,int pid);
    [DllImport("kernel32",SetLastError=true)]static extern uint WaitForSingleObject(Microsoft.Win32.SafeHandles.SafeProcessHandle handle,uint ms);
    [DllImport("kernel32",SetLastError=true)]static extern bool GetExitCodeProcess(Microsoft.Win32.SafeHandles.SafeProcessHandle handle,out uint code);
    [StructLayout(LayoutKind.Sequential)]struct Rect{public int Left,Top,Right,Bottom;}
    [DllImport("user32")]static extern bool GetWindowRect(nint h,out Rect r);
    [DllImport("user32")]static extern nint GetWindowDC(nint h);
    [DllImport("user32")]static extern int ReleaseDC(nint h,nint d);
    [DllImport("user32")]static extern bool PrintWindow(nint h,nint d,uint flags);
    [DllImport("gdi32")]static extern nint CreateCompatibleDC(nint d);
    [DllImport("gdi32")]static extern nint CreateCompatibleBitmap(nint d,int w,int h);
    [DllImport("gdi32")]static extern nint SelectObject(nint d,nint b);
    [DllImport("gdi32")]static extern bool DeleteObject(nint b);
    [DllImport("gdi32")]static extern bool DeleteDC(nint d);
    static (int Width,int Height,string Hash) Capture(nint window,string file)
    {
        Check(!File.Exists(file),"Fresh capture required");
        Check(GetWindowRect(window,out var rect),"Window rectangle unavailable");
        int width=rect.Right-rect.Left,height=rect.Bottom-rect.Top;
        Check(width>300&&height>200&&width<10000&&height<10000,"Unexpected capture dimensions");
        var dc=GetWindowDC(window);var memory=CreateCompatibleDC(dc);var bitmap=CreateCompatibleBitmap(dc,width,height);var old=SelectObject(memory,bitmap);
        try
        {
            Check(PrintWindow(window,memory,2),"Native PrintWindow did not succeed");
            var image=System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(bitmap,0,System.Windows.Int32Rect.Empty,System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            // Accelerated windows may acknowledge PrintWindow while returning an empty surface.
            var pixels=new System.Windows.Media.Imaging.FormatConvertedBitmap(image,System.Windows.Media.PixelFormats.Bgra32,null,0);
            var bytes=new byte[checked(width*height*4)];pixels.CopyPixels(bytes,width*4,0);
            var colors=new HashSet<int>();int nonDark=0;int step=Math.Max(1,bytes.Length/4/40000);
            for(int pixel=0;pixel<bytes.Length/4;pixel+=step){int i=pixel*4;colors.Add(bytes[i]|(bytes[i+1]<<8)|(bytes[i+2]<<16));if(bytes[i]+bytes[i+1]+bytes[i+2]>90)nonDark++;}
            Check(colors.Count>24&&nonDark>100,"Native capture has no verifiable workbench content");
            var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));using(var stream=File.Create(file))encoder.Save(stream);
            return(width,height,Hash(file));
        }
        finally{SelectObject(memory,old);DeleteObject(bitmap);DeleteDC(memory);ReleaseDC(window,dc);}
    }
    static JsonElement Read(string p){using var d=JsonDocument.Parse(File.ReadAllBytes(p));return d.RootElement.Clone();}
    static string Hash(string p){using var f=File.OpenRead(p);return Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant();}
    static void Check(bool c,string s){if(!c)throw new InvalidDataException(s);}
    static void Until(Func<bool> ready,string why){var t=Stopwatch.StartNew();while(t.Elapsed.TotalSeconds<45){if(ready())return;Thread.Sleep(100);}throw new TimeoutException(why);}
    [STAThread]static int Main(string[]args)
    {
        if(args.Length!=4)return 2;var link=Path.GetFullPath(args[0]);var entry=Path.GetFullPath(args[1]);var executable=Path.GetFullPath(args[2]);var output=Path.GetFullPath(args[3]);Process? app=null;
        try
        {
            var desktop=GetThreadDesktop(GetCurrentThreadId());var name=new StringBuilder(256);GetUserObjectInformation(desktop,2,name,512,out _);
            Check(name.ToString().StartsWith("KitaoQA_")&&name.ToString()==Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")&&DesktopFlag(desktop,6,out var input,4,out _)&&input==0,"Non-input owned desktop required");
            Check(File.Exists(link)&&!File.Exists(output)&&!File.Exists(Path.Combine(entry,"active.json")),"Expected inactive experience root and new smoke receipt");
            var databaseExisted=File.Exists(Path.Combine(entry,"runtime/Data/pixel-tart.db"));
            var shortcutHash=Hash(link);var start=DateTime.UtcNow;
            using(var launch=Process.Start(new ProcessStartInfo(link){UseShellExecute=true,Verb="open",ErrorDialog=false})){}
            var activePath=Path.Combine(entry,"active.json");Until(()=>File.Exists(activePath),"Launcher did not create owned receipt");
            var receipt=Read(activePath);app=Process.GetProcessById(receipt.GetProperty("pid").GetInt32());
            Check(app.StartTime.ToUniversalTime()>=start.AddSeconds(-1)&&Path.GetFullPath(app.MainModule!.FileName!)==executable,"Launched process ownership mismatch");
            Check(!receipt.GetProperty("memoryStopGuard").GetBoolean()&&!receipt.GetProperty("servicesStarted").GetBoolean()&&!receipt.GetProperty("startupHook").GetBoolean(),"Unexpected regression/service/hook mode");
            AutomationElement? close=null;bool workbench=false;nint window=0;
            Until(()=>{EnumDesktopWindows(desktop,(h,_)=>{GetWindowThreadProcessId(h,out var pid);if(pid!=app.Id||!IsWindowVisible(h))return true;try{var scope=AutomationElement.FromHandle(h);var wb=scope.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"WorkbenchRoot"));close=scope.FindAll(TreeScope.Descendants,new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),new PropertyCondition(AutomationElement.NameProperty,"关闭窗口"))).Cast<AutomationElement>().FirstOrDefault(x=>!x.Current.IsOffscreen&&x.Current.IsEnabled);if(wb is not null&&!wb.Current.IsOffscreen&&close is not null){workbench=true;window=h;return false;}}catch(ElementNotAvailableException){}return true;},0);return workbench;},"Actual shortcut did not show ordinary workbench on the private desktop");
            var profile=Read(Path.Combine(entry,"profile.json"));var actual=new Dictionary<string,string>();
            foreach(var item in profile.GetProperty("sha256").EnumerateObject()){
                var path=Path.Combine(Path.GetDirectoryName(executable)!,item.Name);Check(Hash(path)==item.Value.GetString(),"Binary changed");
                actual[item.Name]=Hash(path);
                if(item.Name.EndsWith(".exe"))Check(Path.GetFullPath(app.MainModule!.FileName!)==path,"Executable mapping mismatch");
            }
            (int Width,int Height,string Hash)? capture=null;
            string? captureFailure=null;
            try{capture=Capture(window,Path.Combine(Path.GetDirectoryName(output)!,"workbench.png"));}
            catch(InvalidDataException ex){captureFailure=ex.Message;}
            using var ownedHandle=OpenProcess(0x101000,false,app.Id);Check(!ownedHandle.IsInvalid,"Owned process handle unavailable");
            var closeTime=Stopwatch.StartNew();((InvokePattern)close!.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            Check(WaitForSingleObject(ownedHandle,30000)==0&&GetExitCodeProcess(ownedHandle,out var exitCode)&&exitCode==0,"Normal window close failed; owned process retained");
            Until(()=>File.Exists(Path.Combine(entry,"last-exit.json"))&&!File.Exists(activePath),"Launcher did not retire active receipt");
            var exited=Read(Path.Combine(entry,"last-exit.json"));Check(exited.GetProperty("pid").GetInt32()==app.Id&&exited.GetProperty("exitCode").GetInt32()==0,"Exit receipt mismatch");
            Check(Hash(link)==shortcutHash,"Shortcut changed during smoke");
            File.WriteAllText(output,JsonSerializer.Serialize(new{status="PASS",entryName=Path.GetFileName(link),shortcutSha256=shortcutHash,actualShortcutOpened=true,nonInputDesktop=true,workbenchVisible=workbench,appExitCode=0,normalCloseMs=closeTime.Elapsed.TotalMilliseconds,noStartupHook=true,noRegressionMemoryStop=true,noServiceStarted=true,activeRetired=true,databaseExistedBeforeSmoke=databaseExisted,binarySha256=actual,captureMethod="Win32 PrintWindow, ordinary EXE without capture hook",captureWidth=capture?.Width,captureHeight=capture?.Height,captureSha256=capture?.Hash,captureAvailable=capture.HasValue,captureFailure},new JsonSerializerOptions{WriteIndented=true}));
            return 0;
        }
        catch(Exception e){File.WriteAllText(output+".failure.json",JsonSerializer.Serialize(new{status="FAIL",errorType=e.GetType().Name}));File.WriteAllText(output+".private.txt",e.ToString());return 1;}
        finally{if(app is not null&&!app.HasExited){try{app.CloseMainWindow();app.WaitForExit(10000);}catch{}}}
    }
}
