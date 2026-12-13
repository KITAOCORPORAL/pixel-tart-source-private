using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static partial class Driver
{
    delegate bool Visit(nint h, nint p);
    [DllImport("user32")] static extern nint GetThreadDesktop(uint id);
    [DllImport("kernel32")] static extern uint GetCurrentThreadId();
    [DllImport("user32", CharSet=CharSet.Unicode)] static extern bool GetUserObjectInformation(nint h,int i,StringBuilder b,int n,out int used);
    [DllImport("user32",EntryPoint="GetUserObjectInformationW",ExactSpelling=true)] static extern bool DesktopFlag(nint h,int i,out int value,int n,out int used);
    [DllImport("user32")] static extern bool EnumDesktopWindows(nint d, Visit v,nint p);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint h,out int pid);
    [DllImport("user32")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32")] static extern bool EnumChildWindows(nint d,Visit v,nint p);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetClassName(nint h,StringBuilder b,int n);
    [DllImport("user32")] static extern int GetDlgCtrlID(nint h);
    [DllImport("user32")] static extern nint GetParent(nint h);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern nint SendMessageTimeout(nint h,uint m,nint wp,string text,uint f,uint timeout,out nuint sent);
    [DllImport("user32")] static extern bool PostMessage(nint h,uint m,nint wp,nint lp);
    static string root="", exe="", phase="startup";
    static Process app=null!;
    static nint desktop;
    static readonly List<object> results=[]; static int blocked;
    static readonly JsonSerializerOptions Json=new(){WriteIndented=true};
    static string P(string s)=>Path.Combine(root,s);
    static void Write(string s,object value)=>File.WriteAllText(P(s),JsonSerializer.Serialize(value,Json));
    static void Log(string s)=>File.AppendAllText(P("driver.log"),$"{DateTimeOffset.UtcNow:O} {s}\n");
    static List<nint> Windows(){List<nint> rows=[];EnumDesktopWindows(desktop,(h,_)=>{GetWindowThreadProcessId(h,out var pid);if(pid==app.Id&&IsWindowVisible(h))rows.Add(h);return true;},0);return rows;}
    static AutomationElement? Find(string text,ControlType? kind=null,bool enabled=true)
    {
        foreach(var h in Windows()) try {
            var condition=new AndCondition(new OrCondition(new PropertyCondition(AutomationElement.NameProperty,text),new PropertyCondition(AutomationElement.AutomationIdProperty,text)),new PropertyCondition(AutomationElement.IsOffscreenProperty,false));
            foreach(AutomationElement e in AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants,condition))
                if((kind==null||e.Current.ControlType==kind)&&(!enabled||e.Current.IsEnabled))return e;
        }catch(ElementNotAvailableException){}
        return null;
    }
    static void Until(Func<bool> ready,string why,int seconds=15){var t=Stopwatch.StartNew();do{if(app.HasExited)throw new IOException("Product exited: "+app.ExitCode);try{if(ready())return;}catch(ElementNotAvailableException){}Thread.Sleep(120);}while(t.Elapsed.TotalSeconds<seconds);throw new TimeoutException(why);}
    static AutomationElement Wait(string text,ControlType? type=null){AutomationElement? e=null;Until(()=>(e=Find(text,type))!=null,"Missing visible control: "+text);return e!;}
    static void Click(string text,ControlType? type=null){var e=Wait(text,type);if(e.TryGetCurrentPattern(InvokePattern.Pattern,out var p)){ThreadPool.QueueUserWorkItem(_=>{try{((InvokePattern)p).Invoke();}catch(Exception error){Log(error.GetType().Name);}});}else if(e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var x))((ExpandCollapsePattern)x).Expand();else throw new InvalidOperationException("No invoke: "+text);Thread.Sleep(250);}
    static void Set(string name,string value){var e=Wait(name,ControlType.Edit);((ValuePattern)e.GetCurrentPattern(ValuePattern.Pattern)).SetValue(value);Thread.Sleep(150);}
    static void Select(string name,string label){var e=Wait(name,ControlType.ComboBox);((ExpandCollapsePattern)e.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();Thread.Sleep(250);var items=e.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem)).Cast<AutomationElement>();var item=items.Single(x=>x.Current.Name==label||x.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.NameProperty,label))!=null);((SelectionItemPattern)item.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();((ExpandCollapsePattern)e.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse();Thread.Sleep(250);}
    static void Nav(string id){Click("PrimaryNavigation"+id,ControlType.Button);Thread.Sleep(400);}
    static void Inventory(string tag){var rows=new List<object>();foreach(var h in Windows())try{foreach(AutomationElement e in AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants,System.Windows.Automation.Condition.TrueCondition)){var c=e.Current;if(!c.IsOffscreen&&(c.Name!=""||c.AutomationId!=""))rows.Add(new{c.Name,id=c.AutomationId,type=c.ControlType.ProgrammaticName,c.IsEnabled});}}catch(ElementNotAvailableException){}Write(tag+"-ui.private.json",rows);}
    static bool Capture(string tag)
    {
        File.WriteAllText(P("capture.txt"),tag);
        Until(()=>File.Exists(P(tag+".png")),"No rendered frame: "+tag,8);
        return true;
    }
    static string Cls(nint h){var b=new StringBuilder(128);GetClassName(h,b,b.Capacity);return b.ToString();}
    static void FileDialog(string path,bool folder,bool save=false)
    {
        nint dlg=0,edit=0,ok=0;var expected=save?1001:folder?1152:1148;
        Until(()=>{dlg=Windows().FirstOrDefault(h=>Cls(h)=="#32770");if(dlg==0)return false;EnumChildWindows(dlg,(h,_)=>{if(Cls(h)=="Edit")for(var at=h;at!=0&&at!=dlg;at=GetParent(at))if(GetDlgCtrlID(at)==expected){edit=h;break;}if(Cls(h)=="Button"&&GetDlgCtrlID(h)==1)ok=h;return true;},0);return edit!=0&&ok!=0;},"Owned native picker");
        if(SendMessageTimeout(edit,12,0,path,2,2000,out _)==0)throw new IOException("Picker field timeout");PostMessage(dlg,0x111,1,ok);Thread.Sleep(1000);if(Windows().Contains(dlg))PostMessage(dlg,0x111,1,ok);Until(()=>!Windows().Contains(dlg),"Picker close");
    }
    static void Stage(string name,Action action)
    {
        phase=name;Log(name);try{action();if(!app.HasExited)Inventory(name);var screenshot=!app.HasExited&&Capture(name);results.Add(new{stage=name,status="PASS",screenshot});}
        catch(Exception e){blocked++;Inventory(name+"-failure");try{Capture(name+"-failure");}catch{}results.Add(new{stage=name,status="BLOCKED",error=e.Message});Log(e.ToString());}
        Write("RESULTS.private.json",results);
    }
    static void Start()
    {
        var si=new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)!};
        foreach(var key in si.Environment.Keys.Where(k=>k.StartsWith("PIXELTART_",StringComparison.OrdinalIgnoreCase)||k.StartsWith("PIXEL_TART_",StringComparison.OrdinalIgnoreCase)||k.StartsWith("KITAO_",StringComparison.OrdinalIgnoreCase)||k=="DOTNET_STARTUP_HOOKS").ToArray())si.Environment.Remove(key);
        si.Environment["PIXEL_TART_ISOLATED_RUNTIME"]="1";si.Environment["PIXEL_TART_ISOLATED_RUNTIME_ROOT"]=P("runtime");si.Environment["LOCALAPPDATA"]=P("runtime-local");si.Environment["TEMP"]=si.Environment["TMP"]=P("runtime-temp");si.Environment["KITAO_QA_CREATED_DESKTOP"]=Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP");si.Environment["ARCH_CAPTURE_ROOT"]=root;si.Environment["DOTNET_STARTUP_HOOKS"]=Path.Combine(AppContext.BaseDirectory,"WindowCapture.dll");app=Process.Start(si)!;
        Write("launch.private.json",new{app.Id,createdUtc=app.StartTime.ToUniversalTime(),version=FileVersionInfo.GetVersionInfo(exe).ProductVersion,sha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(exe)))});

        Wait("关闭窗口",ControlType.Button);Thread.Sleep(500);
    }
    static void GuardOwned()
    {
        var clock=Stopwatch.StartNew();long privatePeak=0,wsPeak=0;int samples=0;bool stop=false;double cpuSeconds=0;
        using var sampleLog=File.CreateText(P("guard-samples.jsonl"));
        while(!app.HasExited){app.Refresh();privatePeak=Math.Max(privatePeak,app.PrivateMemorySize64);wsPeak=Math.Max(wsPeak,app.PeakWorkingSet64);cpuSeconds=app.TotalProcessorTime.TotalSeconds;samples++;
            sampleLog.WriteLine(JsonSerializer.Serialize(new{elapsedMs=clock.Elapsed.TotalMilliseconds,privateBytes=app.PrivateMemorySize64,workingSetBytes=app.WorkingSet64,privatePeak,wsPeak,cpuSeconds}));if(samples%20==0)sampleLog.Flush();
            if(privatePeak>2L*1024*1024*1024||wsPeak>2L*1024*1024*1024||clock.Elapsed.TotalSeconds>240){stop=true;app.CloseMainWindow();break;}Thread.Sleep(50);}
        Write("guard.json",new{samples,privatePeak,wsPeak,cpuSeconds,totalMs=clock.Elapsed.TotalMilliseconds,stop,exited=app.HasExited,exitCode=app.HasExited?(int?)app.ExitCode:null,limit=2L*1024*1024*1024});
    }
    [STAThread]static int Main(string[] args)
    {
        root=Path.GetFullPath(args[0]);exe=Path.GetFullPath(args[1]);desktop=GetThreadDesktop(GetCurrentThreadId());
        var name=new StringBuilder(256);GetUserObjectInformation(desktop,2,name,512,out _);
        if(!name.ToString().StartsWith("KitaoQA_")||name.ToString()!=Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")||!DesktopFlag(desktop,6,out var input,4,out _)||input!=0||!File.Exists(P("isolated-test.json")))return 4;
        Thread? guard=null;
        try
        {
            Start();guard=new Thread(GuardOwned){IsBackground=true};guard.Start();
            Click("WorkbenchToolboxButton",ControlType.Button);Inventory("toolbox");Click("ToolboxCatalogTool_RawToJpeg",ControlType.Button);
            Wait("添加 RAW（可多选）",ControlType.Button);Click("添加 RAW（可多选）",ControlType.Button);
            var files=Directory.GetFiles(P("sources"),"*.ARW");if(files.Length!=6)throw new IOException("Expected six isolated sources");
            FileDialog(string.Join(" ",files.Select(f=>"\""+Path.GetFullPath(f)+"\"")),false);
            Set("JPG 输出目录",Path.GetFullPath(P("output")));
            Inventory("before-convert");Capture("before-convert");
            var watch=Stopwatch.StartNew();Click("开始转换",ControlType.Button);
            Until(()=>Find("已转换 6 张照片",enabled:false)!=null||Find("转换未完成",enabled:false)!=null,"Batch terminal state",100);
            var elapsed=watch.Elapsed.TotalMilliseconds;Inventory("after-convert");Capture("after-convert");
            var outputs=Directory.GetFiles(P("output"),"*.jpg",SearchOption.AllDirectories);var rows=new List<object>();
            foreach(var file in outputs){using var stream=File.OpenRead(file);var frame=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];rows.Add(new{name=Path.GetFileName(file),bytes=new FileInfo(file).Length,sha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))),width=frame.PixelWidth,height=frame.PixelHeight,bits=frame.Format.BitsPerPixel});}
            Write("RESULT.private.json",new{status=outputs.Length==6&&Find("已转换 6 张照片",enabled:false)!=null?"PASS":"FAIL",elapsedMs=elapsed,sourceCount=files.Length,outputs=rows,originalHashes=files.Select(f=>new{name=Path.GetFileName(f),sha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))}),scope="Ordinary toolbox RAW to JPG, six independent file copies of two Sony RAW samples; not six different cameras"});
            Click("ShellEmergencyCloseButton",ControlType.Button);Wait("WorkbenchToolboxButton",ControlType.Button);Click("关闭窗口");if(!app.WaitForExit(20000))throw new IOException("Normal close pending");guard.Join();Write("close.json",new{surfaceClose="ShellEmergencyCloseButton",normalExit=true,exitCode=app.ExitCode});return 0;
        }
        catch(Exception error){Log(error.ToString());try{Inventory("blocked");Capture("blocked");}catch{}Write("BLOCKED.private.json",new{phase,error=error.GetType().Name});return 1;}
        finally{if(app!=null&&!app.HasExited){app.CloseMainWindow();app.WaitForExit(5000);}if(app!=null&&app.HasExited)guard?.Join();}
    }
}
