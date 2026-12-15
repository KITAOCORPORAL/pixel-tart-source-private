using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Automation;

internal static partial class Driver
{
    private static string ExposureId => Environment.GetEnvironmentVariable("GUANGJING_INTERACTION_SLIDER") ?? "CompactStudioSlider-BasicTone-exposure";
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [DllImport("user32")] private static extern bool ClientToScreen(nint window, ref Point point);
    [DllImport("user32")] private static extern bool AttachThreadInput(uint caller, uint target, bool attach);
    [DllImport("user32")] private static extern nint SetActiveWindow(nint window);
    [DllImport("user32")] private static extern bool GetKeyboardState(byte[] state);
    [DllImport("user32")] private static extern bool SetKeyboardState(byte[] state);
    [DllImport("user32")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32")] private static extern nint SetFocus(nint window);

    private static JsonElement Read(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.Clone();
    }

    [STAThread]
    private static int Main(string[] args)
    {
        root = Path.GetFullPath(args[0]);
        executable = Path.GetFullPath(args[1]);
        work = P("project.ptstudio.json");
        desktop = GetThreadDesktop(GetCurrentThreadId());
        var input = OpenInputDesktop(0, false, 1);
        var name = DesktopName(desktop);
        var inputName = DesktopName(input);
        var isolated = inputName != name && name.StartsWith("KitaoQA_")
            && name == Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP");
        if (input != 0) CloseDesktop(input);
        if (!isolated)
        {
            Log($"Private desktop required: current={name}, input={inputName}, expected={Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")}.");
            return 4;
        }

        var launch = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(executable)! };
        launch.Environment["PIXEL_TART_ISOLATED_RUNTIME"] = "1";
        launch.Environment["PIXEL_TART_ISOLATED_RUNTIME_ROOT"] = P("runtime");
        launch.Environment["LOCALAPPDATA"] = P("runtime-local");
        launch.Environment["TMP"] = launch.Environment["TEMP"] = P("runtime-temp");
        launch.Environment["DOTNET_STARTUP_HOOKS"] = Path.GetFullPath(args[2]);
        launch.Environment["KITAO_EXPOSURE_OBSERVATION"] = root;
        launch.ArgumentList.Add("--workflow-project=" + Read(work).GetProperty("workflowProjectId").GetGuid());
        launch.ArgumentList.Add("--studio-resume=" + work);

        app = Process.Start(launch)!;
        var guard = new Thread(() => Guard("exposure", app));
        guard.Start();
        try
        {
            Write("launch.json", new { app.Id, creationUtc=app.StartTime.ToUniversalTime(), executable, work, name, version = FileVersionInfo.GetVersionInfo(executable).ProductVersion });
            Write("exposure-launch.json", new { app.Id, creationUtc=app.StartTime.ToUniversalTime(), version = FileVersionInfo.GetVersionInfo(executable).ProductVersion });
            Run(args.Length > 3 ? int.Parse(args[3]) : 3);
            Mark("close ordinary window");
            Click("关闭窗口");
            if (!app.WaitForExit(22000) || app.ExitCode != 0) throw new IOException("Normal close failed.");
            return 0;
        }
        catch (Exception error) { Log(error.ToString()); return 1; }
        finally
        {
            if (!app.HasExited)
            {
                app.CloseMainWindow();
                if (!app.WaitForExit(4000) && !app.HasExited) app.Kill();
            }
            guard.Join();
            app.Dispose();
        }
    }

    private static void Run(int gestureCount)
    {
        Wait(e => Name(e,"PhotoExport"), "loaded photo workspace", 150);
        Mark("show normal curve tool"); Click("文件与编辑操作"); Click("所有现有调整工具");
        Click("曲线");
        var requestTime=Stopwatch.GetTimestamp();
        Until(()=>File.Exists(P("curve.json")) && Read(P("curve.json")).GetProperty("ticks").GetInt64()>requestTime && Read(P("curve.json")).GetProperty("settled").ValueKind==JsonValueKind.True,"visible settled curve",35);
        var anchor=Read(P("curve.json"));
        if(Environment.GetEnvironmentVariable("GUANGJING_CURVE_VERIFY")=="1")
        {
            var expected=Read(P("curve-saved.json")).GetProperty("points");
            if(!JsonElement.DeepEquals(anchor.GetProperty("points"),expected))throw new InvalidDataException("Reopened curve differs");
            Write("curve-reopened.json",new { passed=true,points=anchor.GetProperty("points") }); return;
        }
        var window=(nint)anchor.GetProperty("hwnd").GetInt64();var thread=GetWindowThreadProcessId(window,out var process);
        if(process!=app.Id||GetThreadDesktop(thread)!=desktop)throw new InvalidDataException("Curve ownership mismatch");
        if(!AttachThreadInput(GetCurrentThreadId(),thread,true))throw new IOException("Attach private queue");
        try{SetForegroundWindow(window);SetActiveWindow(window);SetFocus(window);}finally{AttachThreadInput(GetCurrentThreadId(),thread,false);}
        if(!SetWindowPos(window,0,-12,-12,0,0,0x1|0x4|0x10))throw new IOException("Position private window");
        File.WriteAllText(P("curve-prepare.request"),"normal BringIntoView and Focus only");
        Until(()=>{var a=Read(P("curve.json"));return a.GetProperty("prepared").GetBoolean()&&a.GetProperty("isVisible").GetBoolean()&&a.GetProperty("descendant").GetBoolean()&&a.GetProperty("hitMatches").GetBoolean()&&a.GetProperty("settled").ValueKind==JsonValueKind.True;},"visible descendant curve hit-test gate",25);anchor=Read(P("curve.json"));Write("curve-ready.json",anchor);
        var origin=new Point();if(!ClientToScreen(window,ref origin))throw new IOException("Map window");
        using var inputs=new StreamWriter(P("input.jsonl")){AutoFlush=true};
        void Mouse(int g,uint m,int b,int x,int y){if(GetWindowThreadProcessId(window,out var pid)!=thread||pid!=app.Id||GetThreadDesktop(thread)!=desktop)throw new IOException("Ownership changed");var ticks=Stopwatch.GetTimestamp();if(!PostMessage(window,m,b,unchecked((nint)((ushort)(x-origin.X)|((uint)(ushort)(y-origin.Y)<<16)))))throw new IOException("Post mouse");inputs.WriteLine(JsonSerializer.Serialize(new{gesture=g,message=m,buttons=b,x,y,ticks}));}
        var l=anchor.GetProperty("left").GetDouble();var r=anchor.GetProperty("right").GetDouble();var t=anchor.GetProperty("top").GetDouble();var btm=anchor.GetProperty("bottom").GetDouble();
        int x=(int)Math.Round(l+(r-l)*.5), y=(int)Math.Round(btm-(btm-t)*.5);
        int fullWidth=anchor.GetProperty("lastDrawWidth").GetInt32(), fullHeight=anchor.GetProperty("lastDrawHeight").GetInt32();
        if(Math.Max(fullWidth,fullHeight)!=1600) throw new InvalidDataException("Missing settled reference preview");
        double pointX=.5, pointY=.5;
        for(int g=0;g<3;g++)
        {
            Mark("curve drag "+g);anchor=Read(P("curve.json"));var generation=anchor.GetProperty("generation").GetInt64();
            var state=new byte[256];if(!AttachThreadInput(GetCurrentThreadId(),thread,true))throw new IOException("Attach mouse");
            double desiredY=pointY+(g%2==0?.17:-.17);long postedAfter=0;
            (int X,int Y) Position(double py){var a=Read(P("curve.json"));return((int)Math.Round(a.GetProperty("left").GetDouble()+(a.GetProperty("right").GetDouble()-a.GetProperty("left").GetDouble())*pointX),(int)Math.Round(a.GetProperty("bottom").GetDouble()-(a.GetProperty("bottom").GetDouble()-a.GetProperty("top").GetDouble())*py));}
            try
            {
                if(!GetKeyboardState(state))throw new IOException("Keyboard state");var p=Position(pointY);Mouse(g,0x200,0,p.X,p.Y);Thread.Sleep(60);var pressed=(byte[])state.Clone();pressed[1]=0x80;SetKeyboardState(pressed);Mouse(g,0x201,1,p.X,p.Y);Thread.Sleep(90);
                for(int step=1;step<=14;step++){p=Position(pointY+(desiredY-pointY)*step/14);Mouse(g,0x200,1,p.X,p.Y);Thread.Sleep(45);}
                p=Position(desiredY);postedAfter=Stopwatch.GetTimestamp();Mouse(g,0x202,0,p.X,p.Y);
            }
            finally{SetKeyboardState(state);AttachThreadInput(GetCurrentThreadId(),thread,false);}
            Until(()=>{var a=Read(P("curve.json"));return a.GetProperty("ticks").GetInt64()>postedAfter && a.GetProperty("generation").GetInt64()>generation && a.GetProperty("settled").ValueKind==JsonValueKind.True && a.GetProperty("lastDrawTicks").GetInt64()>postedAfter && a.GetProperty("lastDrawWidth").GetInt32()==fullWidth && a.GetProperty("lastDrawHeight").GetInt32()==fullHeight;},"new point generation and final rendered curve",30);
            anchor=Read(P("curve.json"));var points=anchor.GetProperty("points").EnumerateArray().ToArray();var actual=points.OrderBy(p=>Math.Abs(p.GetProperty("X").GetDouble()-pointX)).First();
            var actualX=actual.GetProperty("X").GetDouble();var actualY=actual.GetProperty("Y").GetDouble();
            Write("gesture-"+g+".json",new{generation,afterGeneration=anchor.GetProperty("generation").GetInt64(),postedAfter,expectedX=pointX,expectedY=desiredY,actualX,actualY,passed=Math.Abs(actualX-pointX)<.01&&Math.Abs(actualY-desiredY)<.01});
            if(Math.Abs(actualX-pointX)>=.01||Math.Abs(actualY-desiredY)>=.01)throw new InvalidDataException("Curve moved to unexpected point; input/layout mismatch");
            pointX=actualX;pointY=actualY;
        }
        var saved=File.GetLastWriteTimeUtc(work);Click("PhotoExport");Click("保存项目 / 重试保存");Until(()=>File.GetLastWriteTimeUtc(work)>saved,"saved curve",35);
        anchor=Read(P("curve.json"));Write("curve-saved.json",new{points=anchor.GetProperty("points"),passed=true});
        var project=Read(work);var target=project.GetProperty("targets").EnumerateArray().Single(t=>t.GetProperty("id").GetGuid()==project.GetProperty("activeTargetId").GetGuid());
        var variant=target.GetProperty("editVersions").EnumerateArray().Single(v=>v.GetProperty("id").GetGuid()==target.GetProperty("activeEditVersionId").GetGuid());
        Write("saved-stack.json",variant.GetProperty("stack"));
    }
}
