using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Services.Projects;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;

internal static partial class Driver
{
    [DllImport("user32")]
    static extern nint GetThreadDesktop(uint thread);
    [DllImport("kernel32")]
    static extern uint GetCurrentThreadId();
    [DllImport("user32")]
    static extern nint OpenInputDesktop(uint f, bool i, uint a);
    [DllImport("user32")]
    static extern bool CloseDesktop(nint desk);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern bool GetUserObjectInformation(nint h, int i, StringBuilder b, int n, out int s);
    delegate bool Visit(nint h, nint p);
    [DllImport("user32")]
    static extern bool EnumDesktopWindows(nint d, Visit v, nint p);
    [DllImport("user32")]
    static extern bool EnumChildWindows(nint d, Visit v, nint p);
    [DllImport("user32")]
    static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern int GetClassName(nint h, StringBuilder b, int len);
    [DllImport("user32")]
    static extern int GetDlgCtrlID(nint h);
    [DllImport("user32")]
    static extern nint GetParent(nint h);
    [DllImport("user32")]
    static extern bool IsWindow(nint h);
    [DllImport("user32")]
    static extern bool IsWindowVisible(nint h);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern nint SendMessageTimeout(nint h, uint m, nint wp, string text, uint flags, uint timeout, out nuint sent);
    [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")]
    static extern nint ReadText(nint h, uint m, nint wp, StringBuilder text, uint flags, uint timeout, out nuint sent);
    [DllImport("user32")]
    static extern bool PostMessage(nint h, uint msg, nint wp, nint lp);
    const long Limit = 2147483648;
    static string root = "", executable = "", phase = "startup";
    static nint desktop;
    static Process app = null !;
    static readonly object LogLock = new();
    static readonly object ProcessLock = new();
    static string P(string s) => Path.GetFullPath(Path.Combine(root, s));
    static void Write(string file, object data) => File.WriteAllText(P(file), JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
    static void Log(string text)
    {
        lock (LogLock)
            File.AppendAllText(P("ui.log"), $"{DateTimeOffset.UtcNow:O} {text}\n");
    }

    static void Mark(string value)
    {
        phase = value;
        Log(value);
    }

    static string DesktopName(nint h)
    {
        var b = new StringBuilder(255);
        return GetUserObjectInformation(h, 2, b, 510, out _) ? b.ToString() : "?";
    }

    static string Cls(nint h)
    {
        var b = new StringBuilder(255);
        GetClassName(h, b, b.Capacity);
        return b.ToString();
    }

    static List<nint> Windows()
    {
        List<nint> res = [];
        EnumDesktopWindows(desktop, (h, _) =>
        {
            GetWindowThreadProcessId(h, out var p);
            if (p == app.Id && IsWindowVisible(h))
                res.Add(h);
            return true;
        }, 0);
        return res;
    }

    static void Until(Func<bool> ready, string desc, int seconds = 22)
    {
        var timer = Stopwatch.StartNew();
        do
        {
            if (app.HasExited)
                throw new InvalidOperationException($"App exited in {phase}");
            if (ready())
                return;
            Thread.Sleep(125);
        }
        while (timer.Elapsed.TotalSeconds < seconds);
        throw new TimeoutException(desc);
    }

    static void End()
    {
        Mark("normal-exit");
        InvokeVis("关闭窗口", ControlType.Button);
        if (!app.WaitForExit(22000) || app.ExitCode != 0)
            throw new InvalidOperationException("Normal exit failed");
    }

    static void Guard(string pass, Process target)
    {
        var elapsed = Stopwatch.StartNew();
        int samples = 0;
        long privatePeak = 0, wsPeak = 0;
        bool stop = false;
        using (var journal = File.CreateText(P(pass + "-samples.jsonl")))
        {
            while (!target.HasExited)
            {
                target.Refresh();
                if (target.HasExited)
                    break;
                long pb, ws;
                try
                {
                    pb = target.PrivateMemorySize64;
                    ws = target.PeakWorkingSet64;
                }
                catch (InvalidOperationException)when (target.HasExited)
                {
                    break;
                }

                privatePeak = Math.Max(privatePeak, pb);
                wsPeak = Math.Max(wsPeak, ws);
                samples++;
                var sample = new
                {
                    elapsedMs = elapsed.ElapsedMilliseconds,
                    phase,
                    privateBytes = pb,
                    osPeakWorkingSetBytes = ws
                };
                journal.WriteLine(JsonSerializer.Serialize(sample));
                if (samples % 20 == 0)
                    journal.Flush();
                if (pb >= Limit || ws >= Limit || elapsed.Elapsed.TotalSeconds > 400)
                {
                    stop = true;
                    Write(pass + "-STOP.json", sample);
                    lock (ProcessLock)
                        if (!target.HasExited)
                            target.Kill();
                    break;
                }

                Thread.Sleep(50);
            }
        }

        target.WaitForExit();
        Write(pass + "-exit.json", new { target.Id, target.ExitCode, stop, samples, peakPrivateBytes = privatePeak, osPeakWorkingSetBytes = wsPeak });
    }

    static void Dialog(string path, string kind)
    {
        var timer = Stopwatch.StartNew();
        nint dlg = 0, edit = 0, ok = 0;
        int id = kind == "folder" ? 1152 : kind == "save" ? 1001 : 1148;
        while (timer.Elapsed.TotalSeconds < 20)
        {
            if (app.HasExited)
                throw new Exception("App exited");
            dlg = Windows().FirstOrDefault(h => Cls(h) == "#32770");
            if (dlg != 0)
            {
                EnumChildWindows(dlg, (h, _) =>
                {
                    if (Cls(h) == "Edit")
                    {
                        for (var at = h; at != 0 && at != dlg; at = GetParent(at))
                            if (GetDlgCtrlID(at) == id)
                            {
                                edit = h;
                                break;
                            }
                    }

                    if (Cls(h) == "Button" && GetDlgCtrlID(h) == 1)
                        ok = h;
                    return true;
                }, 0);
                if (edit != 0 && ok != 0)
                    break;
            }

            Thread.Sleep(80);
        }

        if (edit == 0 || ok == 0)
            throw new Exception("missing " + kind + " native dialog");
        Thread.Sleep(350);
        if (SendMessageTimeout(edit, 12, 0, path, 2, 2000, out _) == 0)
            throw new Exception("WM_SETTEXT timeout");
        var b = new StringBuilder(4096);
        ReadText(edit, 13, b.Capacity, b, 2, 1000, out _);
        if (b.ToString() != path)
            throw new Exception("native field readback failed");
        PostMessage(dlg, 0x111, 1, ok);
        if (kind == "folder")
        {
            Thread.Sleep(1800);
            if (IsWindow(dlg) && Windows().Contains(dlg))
                PostMessage(dlg, 0x111, 1, ok);
        }

        Log(kind + " confirmed");
    }

    static Guid projectId, targetId, versionId, nodeId;
    static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    const string activeName = "Brush test B";
    static string Doc => P("brush.ptstudio.json");

    static ColorStudioSessionDocument Read() => ColorStudioSessionStore.LoadAsync(Doc).GetAwaiter().GetResult();
    static void Seed()
    {
        projectId = Guid.NewGuid();
        targetId = Guid.NewGuid();
        versionId = Guid.NewGuid();
        nodeId = Guid.NewGuid();
        var rgb = P("B/FRAME.jpg");
        var hash = Hash(rgb);
        var stack = new ColorAdjustmentStack([new(nodeId, ColorStudioNodeType.BasicTone, "Local exposure", NumericParameters: new Dictionary<string, double> { { "exposure", 0 } })]);
        var v = new StudioEditVersion(versionId, activeName, DateTimeOffset.UtcNow, null, null, hash, null, stack, new PixelTartFilmSettings(), ColorStudioMatchEngine.Stable, MatchV4ExecutionMode.Auto)
        {
            IsMain = true
        };
        var target = new ColorStudioSessionTarget(targetId, rgb, null, true, null, stack, v.Film, SourceHash: hash, EditVersions: [v], ActiveEditVersionId: v.Id, CatalogRevision: 0);
        Directory.CreateDirectory(P("runtime/Projects"));
        Write("runtime/Projects/projects.json", new[] { new RAWSelectionAssistant.Core.Models.PhotoProjectRecord { Id = projectId, Name = "Synthetic brush delivery QA", SourceDirectories = [P("B")] } });
        Write("runtime/settings.json", new { WindowWidth = 1600, WindowHeight = 886, WindowLeft = 15, WindowTop = 15, onboardingCompleted = true, onboardingVersion = "2.3.0" });
        ColorStudioSessionStore.SaveCheckedAsync(Doc, new([target], targetId) { EmbeddedVersionsAuthoritative = true, WorkflowProjectId = projectId }, null).GetAwaiter().GetResult();
        Write("seed.json", new { projectId, targetId, versionId, nodeId, sourceSha256 = hash, width = 960, height = 640, hasSeededMask = false, seededExposure = 0 });
    }

    static (Process, Thread) Start(string tag, string binary)
    {
        var start = new ProcessStartInfo(binary)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(binary)!
        };
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("PIXEL_TART_") || k.StartsWith("KITAO_") || k.StartsWith("PIXELTART_")).ToArray())
            start.Environment.Remove(key);
        start.Environment["PIXEL_TART_ISOLATED_RUNTIME"] = "1";
        start.Environment["PIXEL_TART_ISOLATED_RUNTIME_ROOT"] = P("runtime");
        start.Environment["LOCALAPPDATA"] = P("runtime-local");
        start.Environment["TEMP"] = start.Environment["TMP"] = P("runtime-temp");
        start.ArgumentList.Add("--workflow-project=" + projectId);
        start.ArgumentList.Add("--studio-resume=" + Doc);
        start.Environment.Remove("DOTNET_STARTUP_HOOKS");
        app = Process.Start(start)!;
        var target = app;
        Write(tag + "-launch.json", new { target.Id, start = target.StartTime.ToUniversalTime(), version = FileVersionInfo.GetVersionInfo(binary).ProductVersion, exeHash = Hash(binary), dllHash = Hash(Path.ChangeExtension(binary, ".dll")) });
        var guard = new Thread(() => Guard(tag, target));
        guard.Start();
        return (app, guard);
    }

    static void Ensure(bool condition, string detail)
    {
        if (!condition)
            throw new Exception(detail);
    }

    static void QuitOwned((Process p, Thread g) h)
    {
        app = h.p;
        if (!app.HasExited)
        {
            try
            {
                End();
            }
            catch
            {
                if (!app.HasExited)
                    app.Kill();
            }
        }

        h.g.Join();
    }

    [DllImport("user32")]
    static extern uint MapVirtualKey(uint key, uint mode);
    [DllImport("user32")]
    static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32")]
    static extern nint SetActiveWindow(nint hwnd);
    [DllImport("user32")]
    static extern nint SetFocus(nint hwnd);
    [DllImport("user32")]
    static extern bool AttachThreadInput(uint a, uint b, bool enable);
    [DllImport("user32")]
    static extern bool GetGUIThreadInfo(uint thread, ref TI info);
    [DllImport("user32")]
    static extern bool ClientToScreen(nint hwnd, ref POINT pt);
    [DllImport("user32")]
    static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32")]
    static extern nint SetThreadDpiAwarenessContext(nint context);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern int GetWindowText(nint hwnd, StringBuilder s, int n);
    [StructLayout(LayoutKind.Sequential)]
    struct POINT
    {
        public int x, y;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        public int l, t, r, b;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct TI
    {
        public int size, flags;
        public nint active, focus, capture, menu, move, caret;
        public Rect rc;
    }

    static nint own;
    static uint uiThread;
    static string phaseTag = "";
    static AutomationElement? Vis(string name, ControlType? kind = null, bool enabled = true)
    {
        var cond = new OrCondition(new PropertyCondition(AutomationElement.NameProperty, name), new PropertyCondition(AutomationElement.AutomationIdProperty, name), new PropertyCondition(AutomationElement.HelpTextProperty, name));
        foreach (var hwnd in Windows())
        {
            try
            {
                var win = AutomationElement.FromHandle(hwnd);
                var rows = win.FindAll(TreeScope.Descendants, kind is null ? cond : new AndCondition(cond, new PropertyCondition(AutomationElement.ControlTypeProperty, kind)));
                foreach (AutomationElement e in rows)
                {
                    var c = e.Current;
                    if (c.ProcessId == app.Id && !c.IsOffscreen && (!enabled || c.IsEnabled) && !c.BoundingRectangle.IsEmpty)
                        return e;
                }
            }
            catch (ElementNotAvailableException)
            {
            }
        }

        return null;
    }

    static AutomationElement Visible(string name, ControlType? kind = null, bool enabled = true, int seconds = 22)
    {
        AutomationElement? e = null;
        Until(() => (e = Vis(name, kind, enabled))is not null, name, seconds);
        return e!;
    }

    static void InvokeVis(string name, ControlType? kind = null)
    {
        var el = Visible(name, kind);
        Log($"invoke {name}");
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                ((InvokePattern)el.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            }
            catch (Exception e)
            {
                Log(e.Message);
            }
        });
    }

    static string Tool() => Visible("ToolLabel", ControlType.Text).Current.Name;
    static TI Gui()
    {
        var g = new TI
        {
            size = Marshal.SizeOf<TI>()
        };
        GetGUIThreadInfo(uiThread, ref g);
        return g;
    }

    static void FocusOn(AutomationElement e)
    {
        for (int i = 0; i < 4; i++)
        {
            var t = GetCurrentThreadId();
            if (!AttachThreadInput(t, uiThread, true))
                throw new Exception("AttachThreadInput");
            try
            {
                SetForegroundWindow(own);
                SetActiveWindow(own);
                SetFocus(own);
                e.SetFocus();
            }
            finally
            {
                AttachThreadInput(t, uiThread, false);
            }

            Thread.Sleep(120);
            if (Gui().focus == own && e.Current.HasKeyboardFocus)
                return;
            Thread.Sleep(220);
        }

        throw new Exception("document did not get requested keyboard focus");
    }

    static void Key(int vk, bool down)
    {
        Ensure(Gui().focus == own, "foreign or missing keyboard focus");
        var l = (MapVirtualKey((uint)vk, 0) << 16) | 1u;
        if (!down)
            l |= 0xc0000000;
        Ensure(PostMessage(own, down ? 0x100u : 0x101u, vk, unchecked((nint)(int)l)), "PostMessage key");
        Thread.Sleep(235);
    }

    static void Tap(int vk)
    {
        Key(vk, true);
        Key(vk, false);
    }

    static string Title(nint h)
    {
        var b = new StringBuilder(160);
        GetWindowText(h, b, b.Capacity);
        return b.ToString();
    }

    static void Bind(string tag)
    {
        phaseTag = tag;
        Mark("open visible photo grade in " + tag);
        Visible("关闭窗口", ControlType.Button, seconds: 40);
        if (Vis("前后对比", ControlType.Button)is null && Vis("新照片调色页 V1", ControlType.Button)is not null)
            InvokeVis("新照片调色页 V1", ControlType.Button);
        Visible("前后对比", ControlType.Button, seconds: 30);
        own = Windows().First(h => AutomationElement.FromHandle(h).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "R53HoldCompare")) != null);
        uiThread = GetWindowThreadProcessId(own, out var id);
        Ensure(id == app.Id, "window pid");
        Write(tag + "-window.json", new { title = Title(own), dpi = GetDpiForWindow(own), appPid = id });
    }

    static string Save()
    {
        var stamp = File.GetLastWriteTimeUtc(Doc);
        var button = Vis("保存批次", ControlType.Button);
        if (button is not null)
        {
            InvokeVis("保存批次", ControlType.Button);
        }
        else
        {
            InvokeVis("导入 / 导出", ControlType.Button);
            InvokeVis("保存项目 / 重试保存", ControlType.MenuItem);
        }

        Until(() => File.GetLastWriteTimeUtc(Doc) > stamp, "save file timestamp", 20);
        Thread.Sleep(500);
        return Hash(Doc);
    }

    static ColorState State()
    {
        var j = Read();
        var t = j.Targets.Single();
        var v = t.EditVersions!.Single(v => v.Id == t.ActiveEditVersionId);
        var n = v.Stack!.Nodes.Single(n => n.Id == nodeId);
        return new(j.WorkflowProjectId, t.Id, t.Selected, t.ActiveEditVersionId, n.NumericParameters!["exposure"], n.Opacity, n.CompositeVersion, n.LocalMask, t.SourceHash);
    }

    sealed record ColorState(Guid? Project, Guid Target, bool Selected, Guid? Version, double Exposure, double Opacity, int CompositeVersion, StudioLocalMask? Mask, string? SourceHash);
    static void Exposure(double expected)
    {
        var slider = Visible("CompactStudioSlider-BasicTone-exposure", ControlType.Slider, seconds: 20);
        var p = (RangeValuePattern)slider.GetCurrentPattern(RangeValuePattern.Pattern);
        p.SetValue(expected);
        Until(() => Math.Abs(p.Current.Value - expected) < .001, "read back requested exposure", 10);
        Log("exposure UI " + p.Current.Value);
    }

    static void EnterBrush()
    {
        var focus = Visible("前后对比", ControlType.Button);
        FocusOn(focus);
        Tap(0x42);
        Until(() => Tool().StartsWith("画笔"), "B selects brush");
    }

    static System.Windows.Rect PhysicalViewport()
    {
        var fit = Visible("适应", ControlType.Button).Current.BoundingRectangle;
        var compare = Visible("前后对比", ControlType.Button).Current.BoundingRectangle;
        var topBar = Visible("导入 / 导出", ControlType.Button).Current.BoundingRectangle;
        double scale = GetDpiForWindow(own) / 96d;
        // Both bottom anchors are at 8 DIP plus 1 DIP Button margin. Image border uses 12 DIP.
        // Darkroom toolbar 34 DIP with a centered 24 DIP button.
        var left = fit.Left + 3 * scale;
        var right = compare.Right - 3 * scale;
        var top = topBar.Bottom + 17 * scale;
        var bottom = compare.Bottom - 4 * scale;
        if (left > right || top > bottom || right - left < 450 || bottom - top < 350)
            throw new Exception("not the visible default darkroom viewport");
        return new System.Windows.Rect(left, top, right - left, bottom - top);
    }

    [DllImport("user32", SetLastError = true)]
    static extern bool SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);
    static void ExportControl(string tag)
    {
        var dir = P("control-" + tag);
        Directory.CreateDirectory(dir);
        // Legacy controls route to the same exposed selected-source encoder, without online confirmation.
        if (Vis("导出", ControlType.Button)is not null)
        {
            InvokeVis("导出", ControlType.Button);
            InvokeVis("快速导出所选", ControlType.MenuItem);
            Dialog(dir, "folder");
        }
        else
        {
            InvokeVis("导入 / 导出", ControlType.Button);
            InvokeVis("导出主变体…", ControlType.MenuItem);
            var outLabel = Visible("导出所选", ControlType.Button, seconds: 12);
            InvokeVis(outLabel.Current.Name, ControlType.Button);
            Dialog(dir, "folder");
        }

        Until(() => Directory.GetFiles(dir, "*.kitao-export.json").Length == 1, "one product control output", 42);
    }

    static POINT Pt(double x, double y)
    {
        var o = new POINT();
        Ensure(ClientToScreen(own, ref o), "client origin");
        return new POINT
        {
            x = (int)Math.Round(x) - o.x,
            y = (int)Math.Round(y) - o.y
        };
    }

    static void MouseMsg(uint message, nint buttons, POINT pt)
    {
        Ensure(GetWindowThreadProcessId(own, out var p) == uiThread && p == app.Id && GetThreadDesktop(uiThread) == desktop, "pointer window ownership");
        Ensure(PostMessage(own, message, buttons, unchecked((nint)((ushort)pt.x | ((uint)(ushort)pt.y << 16)))), "post pointer");
        Thread.Sleep(135);
    }
}
