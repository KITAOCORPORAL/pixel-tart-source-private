using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;

internal static partial class Driver
{
    [DllImport("user32", EntryPoint="GetUserObjectInformationW", ExactSpelling=true)]
    static extern bool DesktopFlag(nint handle,int index,out int flag,int size,out int used);
    static AutomationElement Visible(string name,ControlType? kind=null) => Wait(e=>Name(e,name)&&!e.Current.IsOffscreen&&(kind==null||e.Current.ControlType==kind),name,45);
    static void Press(string label) { Visible(label); Click(label); }
    static JsonElement Read(string path) { using var j=JsonDocument.Parse(File.ReadAllBytes(path)); return j.RootElement.Clone(); }
    static void SaveAs(string path)
    {
        nint dialog=0,edit=0,ok=0;
        Until(()=>{dialog=Windows().FirstOrDefault(h=>Cls(h)=="#32770");if(dialog==0)return false;
            EnumChildWindows(dialog,(h,_)=>{if(Cls(h)=="Edit")for(var p=h;p!=0&&p!=dialog;p=GetParent(p))if(GetDlgCtrlID(p)==1001){edit=h;break;}
                if(Cls(h)=="Button"&&GetDlgCtrlID(h)==1)ok=h;return true;},0);return edit!=0&&ok!=0;},"owned save dialog");
        if(SendMessageTimeout(edit,12,0,path,2,2000,out _)==0)throw new IOException("Save path rejected");
        var b=new StringBuilder(4096);ReadText(edit,13,b.Capacity,b,2,1000,out _);if(b.ToString()!=path)throw new IOException("Save path readback mismatch");
        PostMessage(dialog,0x111,1,ok);Until(()=>!Windows().Contains(dialog),"Save dialog closed");
    }
    static void Save(string snapshot)
    {
        var exists=File.Exists(work);var modified=File.GetLastWriteTimeUtc(work);
        InvokeVisibleId("PhotoExport",ControlType.Button);Press("保存项目 / 重试保存");if(!exists)SaveAs(work);
        Until(()=>File.Exists(work)&&File.GetLastWriteTimeUtc(work)!=modified,"work file saved",45);
        File.Copy(work,P(snapshot+".json"));var doc=Read(work);var target=doc.GetProperty("targets").EnumerateArray().Single();
        if(Path.GetFullPath(target.GetProperty("path").GetString()!)!=Path.GetFullPath(Directory.GetFiles(P("sources"),"*.ARW").Single()))throw new IOException("Wrong indexed target");
    }
    static void Format(string label,string help)
    {
        var dlg=Visible("导出 · 当前处理链",ControlType.Window);nint window=dlg.Current.NativeWindowHandle;
        var combo=dlg.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.NameProperty,"快速导出格式"));
        if(!Windows().Contains(window)||combo==null||combo.Current.IsOffscreen)throw new IOException("Normal export dialog missing");
        bool IsSelected()=>combo.Current.HelpText.StartsWith(help,StringComparison.Ordinal)||combo.TryGetCurrentPattern(SelectionPattern.Pattern,out var s)&&((SelectionPattern)s).Current.GetSelection().Any(e=>e.Current.Name==label);
        if(IsSelected())return;
        var option=combo.FindFirst(TreeScope.Descendants,new AndCondition(new PropertyCondition(AutomationElement.NameProperty,label),new PropertyCondition(AutomationElement.IsSelectionItemPatternAvailableProperty,true)));
        if(option?.TryGetCurrentPattern(SelectionItemPattern.Pattern,out var item)==true) {((SelectionItemPattern)item).Select();if(IsSelected())return;}
        var tid=GetWindowThreadProcessId(window,out var pid);if(pid!=app.Id||!AttachThreadInput(GetCurrentThreadId(),tid,true))throw new IOException("Cannot target export chooser");
        try{SetForegroundWindow(window);SetFocus(window);combo.SetFocus();void Key(int key){var flags=(MapVirtualKey((uint)key,0)<<16)|1u;PostMessage(window,0x100,key,(nint)flags);PostMessage(window,0x101,key,unchecked((nint)(int)(flags|0xc0000000)));Thread.Sleep(120);}
            Key(0x24);for(int i=0;i<4&&!IsSelected();i++)Key(0x28);Until(IsSelected,"selected "+label,5);}
        finally{AttachThreadInput(GetCurrentThreadId(),tid,false);}
    }
    static void Export(string tag,bool jpeg)
    {
        var dir=P(tag);Directory.CreateDirectory(dir);if(Directory.GetFileSystemEntries(dir).Length!=0)throw new IOException("Output must be empty");
        Mark(tag);InvokeVisibleId("PhotoExport",ControlType.Button);Press("导出主变体…");
        Format(jpeg?"JPEG 8 位":"TIFF 16 位",jpeg?"JPEG ·":"TIFF ·");Press("导出所选");Folder(dir);
        Until(()=>Directory.GetFiles(dir,"*.kitao-export.json").Length==1,"finished "+tag,100);Press("取消");Until(()=>Find(e=>Name(e,"导出所选")&&!e.Current.IsOffscreen)==null,"closed export dialog");
    }
    static void Fresh()
    {
        Wait(e=>!e.Current.IsOffscreen&&e.Current.ControlType==ControlType.Button,"ordinary window",42);Shortcut('N',true);
        Visible("添加照片来源目录",ControlType.Button);Press("4  输出交付");var field=Visible("ProjectNameInput",ControlType.Edit);
        ((ValuePattern)field.GetCurrentPattern(ValuePattern.Pattern)).SetValue("Sony 公司原片曝光与交付");Press("1  来源与索引");Press("添加照片来源目录");Folder(P("sources"));
        Mark("index one company RAW");Press("ScanButton");Visible("拖入选片文件或粘贴编号",ControlType.Text);
        if(Find(e=>Name(e,"WorkflowEditIndexedPhotos")&&!e.Current.IsOffscreen)==null)Press("1  来源与索引");
        Press("WorkflowEditIndexedPhotos");Visible("PhotoStrip",ControlType.List);Save("base-work");Export("ungraded",false);
        Press("复制 F3");Press("文件与编辑操作");Press("变体与历史");Press("设主变体");Press("文件与编辑操作");Press("所有现有调整工具");
        var slider=Wait(e=>Name(e,"CompactStudioSlider-BasicTone-exposure")&&e.Current.IsEnabled,"product exposure slider");if(slider.Current.IsOffscreen)slider.SetFocus();
        Until(()=>!slider.Current.IsOffscreen,"exposure slider visible");var pattern=(RangeValuePattern)slider.GetCurrentPattern(RangeValuePattern.Pattern);
        var before=pattern.Current.Value;if(Math.Abs(before)>.001)throw new IOException("Expected zero-exposure source");pattern.SetValue(1.0);Until(()=>Math.Abs(pattern.Current.Value-1.0)<.001,"EV readback");
        Write("exposure-ui.json",new { before,after=pattern.Current.Value });Save("graded-work");Export("tiff",false);CaptureIdentity("fresh");
    }
    static void CaptureIdentity(string pass)
    {
        var info=new ProcessStartInfo("python"){UseShellExecute=false,CreateNoWindow=true};foreach(var a in new[]{"-B",Path.Combine(AppContext.BaseDirectory,"mapped.py"),app.Id.ToString(),executable,P(pass+"-mapped.json")})info.ArgumentList.Add(a);
        using var verifier=Process.Start(info)!;verifier.WaitForExit();if(verifier.ExitCode!=0)throw new IOException("Program module verification failed");
    }
    [STAThread] static int Main(string[] args)
    {
        root=Path.GetFullPath(args[0]);executable=Path.GetFullPath(args[1]);work=P("project.ptstudio.json");desktop=GetThreadDesktop(GetCurrentThreadId());
        if(DesktopName(desktop)!=Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")||!DesktopName(desktop).StartsWith("KitaoQA_")||!DesktopFlag(desktop,6,out var input,4,out _)||input!=0)return 9;
        var pass=args[2];var resume=pass=="reopen";
        var start=new ProcessStartInfo(executable){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(executable)!};
        foreach(var key in start.Environment.Keys.Where(k=>k.StartsWith("PIXELTART_",StringComparison.OrdinalIgnoreCase)||k.StartsWith("PIXEL_TART_",StringComparison.OrdinalIgnoreCase)||k=="DOTNET_STARTUP_HOOKS").ToArray())start.Environment.Remove(key);
        start.Environment["PIXEL_TART_ISOLATED_RUNTIME"]="1";start.Environment["PIXEL_TART_ISOLATED_RUNTIME_ROOT"]=P("runtime");start.Environment["LOCALAPPDATA"]=P("runtime-local");start.Environment["TEMP"]=start.Environment["TMP"]=P("runtime-temp");
        if(resume){var id=Read(work).GetProperty("workflowProjectId").GetGuid();start.ArgumentList.Add("--workflow-project="+id);start.ArgumentList.Add("--studio-resume="+work);}
        app=Process.Start(start)!;var child=app;var g=new Thread(()=>Guard(pass,child));g.Start();
        Write(pass+"-launch.json",new{child.Id,creationUtc=child.StartTime.ToUniversalTime(),version=FileVersionInfo.GetVersionInfo(executable).ProductVersion});
        try{if(resume){Visible("PhotoStrip",ControlType.List);Export("jpeg",true);CaptureIdentity(pass);}else Fresh();Press("关闭窗口");if(!app.WaitForExit(30000)||app.ExitCode!=0)throw new IOException("Product did not exit normally");return 0;}
        catch(Exception ex){Log(ex.ToString());try{Write(pass+"-failure-ui.json",Elements().Where(e=>!e.Current.IsOffscreen).Select(e=>new {id=e.Current.AutomationId,name=e.Current.Name,help=e.Current.HelpText}).ToArray());}catch{}return 1;}
        finally{if(!child.HasExited){child.CloseMainWindow();if(!child.WaitForExit(6000)&&!child.HasExited)child.Kill();}g.Join();child.Dispose();}
    }
}
