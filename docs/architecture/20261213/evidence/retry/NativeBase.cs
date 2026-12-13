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
        si.Environment["PIXELTART_SELECTION_ENDPOINT"]=Environment.GetEnvironmentVariable("RETRY_ENDPOINT");si.Environment["PIXELTART_SELECTION_OWNER_KEY"]=Environment.GetEnvironmentVariable("RETRY_OWNER_KEY");si.Environment["PIXEL_TART_ISOLATED_RUNTIME"]="1";si.Environment["PIXEL_TART_ISOLATED_RUNTIME_ROOT"]=P("runtime");si.Environment["LOCALAPPDATA"]=P("runtime-local");si.Environment["TEMP"]=si.Environment["TMP"]=P("runtime-temp");si.Environment["KITAO_QA_CREATED_DESKTOP"]=Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP");si.Environment["ARCH_CAPTURE_ROOT"]=root;si.Environment["DOTNET_STARTUP_HOOKS"]=Path.Combine(AppContext.BaseDirectory,"WindowCapture.dll");app=Process.Start(si)!;
        Write("launch.private.json",new{app.Id,createdUtc=app.StartTime.ToUniversalTime(),version=FileVersionInfo.GetVersionInfo(exe).ProductVersion,sha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(exe)))});
        StartWatchCloseGuard();
        Wait("关闭窗口",ControlType.Button);Thread.Sleep(500);
    }
    static void Synthetic()
    {
        Directory.CreateDirectory(P("sources"));Directory.CreateDirectory(P("watch"));Directory.CreateDirectory(P("runtime-temp"));var pixels=new byte[640*480*3];for(var y=0;y<480;y++)for(var x=0;x<640;x++){var i=(y*640+x)*3;pixels[i]=(byte)(x*255/639);pixels[i+1]=(byte)(y*255/479);pixels[i+2]=96;}
        var bitmap=BitmapSource.Create(640,480,96,96,PixelFormats.Rgb24,null,pixels,640*3);var enc=new JpegBitmapEncoder{QualityLevel=90};enc.Frames.Add(BitmapFrame.Create(bitmap));using var f=File.Create(P("sources/ARCH_0001.jpg"));enc.Save(f);
    }
}
