using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Automation;

internal static partial class Driver
{
    [DllImport("user32")] static extern bool GetKeyboardState(byte[] state);
    [DllImport("user32")] static extern bool SetKeyboardState(byte[] state);

    static JsonElement Snap(string name)
    {
        var ticket=P("snap-request.txt"); File.WriteAllText(ticket+".tmp",name); File.Move(ticket+".tmp",ticket,true);
        var path=P("snap-"+name+".json");
        Until(()=>File.Exists(path),"No viewport observation: "+name,20);
        return JsonDocument.Parse(File.ReadAllBytes(path)).RootElement.Clone();
    }
    static POINT Pointer(JsonElement frame, double frac)
    {
        var box=frame.GetProperty("screen");
        return Pt(box[0].GetDouble()+frac*box[2].GetDouble(),box[1].GetDouble()+.45*box[3].GetDouble());
    }
    static void Drag(string name, JsonElement frame, double from, double to)
    {
        Mark(name); var first=Pointer(frame,from); var last=Pointer(frame,to);
        MouseMsg(0x200,0,first); Ensure(Gui().capture==0,"Previous capture before "+name+" (class="+Cls(Gui().capture)+", own="+(Gui().capture==own)+")");
        var tid=GetCurrentThreadId();var was=new byte[256];
        Ensure(AttachThreadInput(tid,uiThread,true),"private input queue");
        try
        {
            Ensure(GetKeyboardState(was),"private key state");var pressed=(byte[])was.Clone();pressed[1]|=0x80;
            Ensure(SetKeyboardState(pressed),"set held button within private queue");
            MouseMsg(0x201,1,first); Ensure(Gui().capture==own,"no product capture: "+name);Snap(name+"-down");
            MouseMsg(0x200,1,Pointer(frame,(from+to)/2)); MouseMsg(0x200,1,last);Snap(name+"-held");
        }
        finally {SetKeyboardState(was);AttachThreadInput(tid,uiThread,false);}
        MouseMsg(0x202,0,last);Ensure(Gui().capture==0,"left-up did not release: "+name);Snap(name+"-up");
        MouseMsg(0x200,0,Pointer(frame,.63)); Snap(name+"-empty");
    }
    static void VisiblePhotoActualSize()
    {
        var compare=Visible("前后对比",ControlType.Button).Current.BoundingRectangle;
        var main=AutomationElement.FromHandle(own);
        var candidates=main.FindAll(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.NameProperty,"100%"),
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button)))
            .Cast<AutomationElement>().Where(e => !e.Current.IsOffscreen && e.Current.IsEnabled && !e.Current.BoundingRectangle.IsEmpty)
            .OrderBy(e=>Math.Abs(e.Current.BoundingRectangle.Top-compare.Top)).ToList();
        Ensure(candidates.Count>0,"no visible 100% button");
        var selected=candidates[0];var rect=selected.Current.BoundingRectangle;
        Ensure(Math.Abs(rect.Top-compare.Top)<60,"100% button outside viewport bottom toolbar");
        Log("invoke bottom viewport 100%");((InvokePattern)selected.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    }
    static JsonElement ModeControl(string name, string wanted, int key)
    {
        for (int attempt=0; attempt<3; attempt++)
        {
            FocusOn(Visible("前后对比",ControlType.Button));
            var tid=GetCurrentThreadId();var was=new byte[256];
            Ensure(AttachThreadInput(tid,uiThread,true),"private keyboard queue");
            try
            {
                Ensure(GetKeyboardState(was),"keyboard state");var clean=(byte[])was.Clone();
                foreach(var modifier in new[]{0x10,0x11,0x12,0x5B,0x5C,0xA0,0xA1,0xA2,0xA3,0xA4,0xA5}) clean[modifier]=0;
                Ensure(SetKeyboardState(clean),"clear modifiers on private desktop");
                Key(key,true);
                try
                {
                    for(int tick=0;tick<4;tick++)
                    {
                        var sample=Snap($"{name}-attempt-{attempt}-{tick}");
                        if(sample.GetProperty("mode").GetString()==wanted)
                        {
                            File.WriteAllText(P("snap-"+name+".json"),sample.GetRawText());return sample;
                        }
                        Thread.Sleep(180);
                    }
                }
                finally {Key(key,false);}
            }
            finally {SetKeyboardState(was);AttachThreadInput(tid,uiThread,false);}
            Thread.Sleep(200);
        }
        throw new InvalidOperationException("Visible mode did not become "+wanted);
    }
    static void HoldOriginalButton(string checkpoint)
    {
        var rect=Visible("前后对比",ControlType.Button).Current.BoundingRectangle;
        var button=Pt(rect.Left+rect.Width/2,rect.Top+rect.Height/2);
        MouseMsg(0x200,0,button);MouseMsg(0x201,1,button);
        try {Thread.Sleep(300);Snap(checkpoint);} finally {MouseMsg(0x202,0,button);}
    }
    static void RunSplit(string hook)
    {
        var start=new ProcessStartInfo(executable){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(executable)!};
        foreach(var key in start.Environment.Keys.Where(k=>k.StartsWith("PIXEL_TART_")||k.StartsWith("KITAO_")||k.StartsWith("PIXELTART_")).ToArray())start.Environment.Remove(key);
        start.Environment["PIXEL_TART_ISOLATED_RUNTIME"]="1";start.Environment["PIXEL_TART_ISOLATED_RUNTIME_ROOT"]=P("runtime");
        start.Environment["LOCALAPPDATA"]=P("runtime-local");start.Environment["TEMP"]=start.Environment["TMP"]=P("runtime-temp");
        start.Environment["KITAO_DARKROOM_MEMORY_TRACE"]="1";start.Environment["DOTNET_STARTUP_HOOKS"]=hook; start.Environment["KITAO_SPLIT_OBSERVATION"]=root;
        start.ArgumentList.Add("--workflow-project="+File.ReadAllText(P("project-id.txt")).Trim());start.ArgumentList.Add("--studio-resume="+P("work.ptstudio.json"));
        app=Process.Start(start)!; var child=app;var guard=new Thread(()=>Guard("ordinary",child));guard.Start();
        try
        {
            Write("identity.json",new {child.Id, createdUtc=child.StartTime.ToUniversalTime(),version=FileVersionInfo.GetVersionInfo(executable).ProductVersion,
                exe=Hash(executable),dll=Hash(Path.ChangeExtension(executable,".dll")),core=Hash(Path.Combine(start.WorkingDirectory,"RAWSelectionAssistant.Core.dll"))});
            Bind("ordinary");Ensure(SetWindowPos(own,0,-12,-12,0,0,0x1|0x4|0x10),"position private window");
            Mark("fit");InvokeVis("适应",ControlType.Button);Thread.Sleep(500);Snap("fit");
            bool captureFit = File.Exists(P("capture-fit.flag")) || FileVersionInfo.GetVersionInfo(executable).ProductVersion == "2.3.0+c8e23e3af20c999656406edf968e258a1dce4db8";
            if(captureFit)
            {
                Mark("fit-controls");HoldOriginalButton("fit-original");Thread.Sleep(350);Snap("fit-adjusted");
                ModeControl("fit-middle","左右对比",0x57);
            }
            Mark("100");bool photoActual=Vis("PhotoActualSize",ControlType.Button)!=null;
            if (photoActual) InvokeVis("PhotoActualSize",ControlType.Button);else VisiblePhotoActualSize();
            if(photoActual)
            {
                var trace=P("runtime/darkroom-memory.jsonl");
                Until(()=>File.Exists(trace)&&File.ReadLines(trace).Where(l=>l.Contains("viewport-actual-100-processed")).Any(l=>l.Contains("321490944")),"100 percent full-resolution processing checkpoint",40);
            }
            Thread.Sleep(650);
            if(captureFit)
            {
                ModeControl("100-before","原片",0xDC);
                ModeControl("100-after","仿色结果",0xDC);
            }
            var actual=Snap("actual");Ensure(actual.GetProperty("zoom").GetDouble()==1,"100% action did not set photo zoom");Mark("original-control");
            // The earlier frozen branch uses B to hold original. The brush branch
            // offers the same control through the visible press-and-hold button.
            if(photoActual) ModeControl("original","原片",0x42);
            else
            {
                HoldOriginalButton("original");
            }
            Thread.Sleep(500);Snap("adjusted");Mark("split");var frame=ModeControl("middle","左右对比",0x57);
            Drag("to-left",frame,.5,-.015); Drag("to-right",frame,.002,1.015); Drag("to-center",frame,.998,.5);
            Mark("closing-request"); InvokeVis("关闭窗口",ControlType.Button);
            Ensure(app.WaitForExit(30000)&&app.ExitCode==0,"normal close did not finish");
        }
        finally {QuitOwned((child,guard));}
    }
    [STAThread] static int Main(string[] args)
    {
        root=Path.GetFullPath(args[0]);executable=Path.GetFullPath(args[1]);SetThreadDpiAwarenessContext(-4);
        desktop=GetThreadDesktop(GetCurrentThreadId());var input=OpenInputDesktop(0,false,1);var name=DesktopName(desktop);
        var safe=input!=0&&name!=DesktopName(input)&&name==Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")&&name.StartsWith("KitaoQA_");
        if(input!=0) CloseDesktop(input);if(!safe)return 4;
        try {RunSplit(Path.GetFullPath(args[2]));return 0;} catch(Exception e){Log(e.ToString());return 1;}
    }
}
