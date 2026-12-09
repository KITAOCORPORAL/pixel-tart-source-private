using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;
using UiaCondition = System.Windows.Automation.Condition;

internal static partial class Driver
{
    [DllImport("user32")] static extern nint GetThreadDesktop(uint thread);
    [DllImport("kernel32")] static extern uint GetCurrentThreadId();
    [DllImport("user32")] static extern nint OpenInputDesktop(uint f, bool i, uint a);
    [DllImport("user32")] static extern bool CloseDesktop(nint desk);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool GetUserObjectInformation(nint h, int i, StringBuilder b, int n, out int s);
    delegate bool Visit(nint h, nint p);
    [DllImport("user32")] static extern bool EnumDesktopWindows(nint d, Visit v, nint p);
    [DllImport("user32")] static extern bool EnumChildWindows(nint d, Visit v, nint p);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(nint h, StringBuilder b, int len);
    [DllImport("user32")] static extern int GetDlgCtrlID(nint h);
    [DllImport("user32")] static extern nint GetParent(nint h);
    [DllImport("user32")] static extern bool IsWindow(nint h);
    [DllImport("user32")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint SendMessageTimeout(nint h, uint m, nint wp, string text, uint flags, uint timeout, out nuint sent);
    [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")] static extern nint ReadText(nint h, uint m, nint wp, StringBuilder text, uint flags, uint timeout, out nuint sent);
    [DllImport("user32")] static extern bool PostMessage(nint h, uint msg, nint wp, nint lp);

    const long Limit = 2L * 1024 * 1024 * 1024;
    static string root = "", executable = "", phase = "startup";
    static string work = "";
    static nint desktop;
    static Process app = null!;
    static readonly object LogLock = new();
    static readonly object ProcessLock = new();
    static string P(string s) => Path.GetFullPath(Path.Combine(root, s));
    static void Write(string file, object data) => File.WriteAllText(P(file), JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
    static void Log(string text) { lock (LogLock) File.AppendAllText(P("ui.log"), $"{DateTimeOffset.UtcNow:O} {text}\n"); }
    static void Mark(string value) { phase = value; Log(value); }
    static string DesktopName(nint h) { var b = new StringBuilder(255); return GetUserObjectInformation(h, 2, b, 510, out _) ? b.ToString() : "?"; }
    static string Cls(nint h) { var b = new StringBuilder(255); GetClassName(h, b, b.Capacity); return b.ToString(); }
    static List<nint> Windows() { List<nint> res = []; EnumDesktopWindows(desktop, (h, _) => { GetWindowThreadProcessId(h, out var p); if (p == app.Id && IsWindowVisible(h)) res.Add(h); return true; }, 0); return res; }
    static IEnumerable<AutomationElement> Elements()
    {
        foreach (var h in Windows())
        {
            AutomationElementCollection nodes;
            try { nodes = AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants, UiaCondition.TrueCondition); }
            catch (ElementNotAvailableException) { continue; }
            foreach (AutomationElement node in nodes) yield return node;
        }
    }
    static AutomationElement? Find(Func<AutomationElement, bool> match)
    {
        foreach (var node in Elements())
        {
            try { if (node.Current.IsEnabled && node.Current.ProcessId == app.Id && match(node)) return node; }
            catch (ElementNotAvailableException) { }
        }
        return null;
    }
    static void Until(Func<bool> ready, string desc, int seconds = 22)
    {
        var timer = Stopwatch.StartNew();
        do { if (app.HasExited) throw new InvalidOperationException($"App exited in {phase}"); if (ready()) return; Thread.Sleep(125); } while (timer.Elapsed.TotalSeconds < seconds);
        throw new TimeoutException(desc);
    }
    static AutomationElement Wait(Func<AutomationElement, bool> match, string desc, int seconds = 22)
    {
        AutomationElement? hit = null;
        Until(() => (hit = Find(match)) != null, "Missing " + desc, seconds);
        return hit!;
    }
    static bool Name(AutomationElement e, string n) => e.Current.Name == n || e.Current.AutomationId == n;
    static void Click(params string[] names)
    {
        var hit = Wait(x => names.Any(n => Name(x, n)) && x.TryGetCurrentPattern(InvokePattern.Pattern, out _), string.Join("/", names));
        Log($"invoke {hit.Current.Name} [{hit.Current.AutomationId}]");
        ThreadPool.QueueUserWorkItem(_ => { try { ((InvokePattern)hit.GetCurrentPattern(InvokePattern.Pattern)).Invoke(); } catch (Exception ex) { Log(ex.GetType().Name); } });
    }
    static void InvokeVisibleId(string id, ControlType kind)
    {
        var hit = Wait(e => e.Current.AutomationId == id && e.Current.ControlType == kind && !e.Current.IsOffscreen &&
            !e.Current.BoundingRectangle.IsEmpty && e.Current.BoundingRectangle.Width > 0 && e.Current.BoundingRectangle.Height > 0 &&
            e.TryGetCurrentPattern(InvokePattern.Pattern, out _), "visible ordinary command " + id, 25);
        var state = hit.Current;
        Log($"visible command: {id} type={state.ControlType.ProgrammaticName} offscreen={state.IsOffscreen} enabled={state.IsEnabled} desktop={DesktopName(desktop)} samePid={state.ProcessId == app.Id} bounds={state.BoundingRectangle.Width:F0}x{state.BoundingRectangle.Height:F0}");
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { ((InvokePattern)hit.GetCurrentPattern(InvokePattern.Pattern)).Invoke(); }
            catch (Exception e) { Log("invoke transient: " + e.GetType().Name); }
        });
    }
    static void VisibleCustomerExport()
    {
        InvokeVisibleId("PhotoExport", ControlType.Button);
        InvokeVisibleId("PhotoExportCustomerSelection", ControlType.MenuItem);
    }
    static void Folder(string path)
    {
        nint dlg = 0, edit = 0, ok = 0;
        Until(() => {
            dlg = Windows().FirstOrDefault(h => Cls(h) == "#32770");
            if (dlg == 0) return false;
            EnumChildWindows(dlg, (h, _) => {
                if (Cls(h) == "Edit") for (var at = h; at != 0 && at != dlg; at = GetParent(at)) if (GetDlgCtrlID(at) == 1152) { edit = h; break; }
                if (Cls(h) == "Button" && GetDlgCtrlID(h) == 1) ok = h;
                return true;
            }, 0);
            return edit != 0 && ok != 0;
        }, "Owned folder picker");
        Thread.Sleep(425);
        if (SendMessageTimeout(edit, 12, 0, path, 2, 2000, out _) == 0) throw new InvalidOperationException("Folder path timeout");
        var b = new StringBuilder(4096);
        ReadText(edit, 13, b.Capacity, b, 2, 1000, out _);
        if (b.ToString() != path) throw new InvalidOperationException("Folder field mismatch");
        if (!PostMessage(dlg, 0x111, 1, ok)) throw new InvalidOperationException("Folder submit failed");
        Thread.Sleep(1600);
        if (IsWindow(dlg) && Windows().Contains(dlg)) PostMessage(dlg, 0x111, 1, ok);
        Until(() => !Windows().Contains(dlg), "Folder dialog did not close", 10);
        Log("verified path accepted: " + Path.GetFileName(path));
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
                long pb = target.PrivateMemorySize64, ws = target.PeakWorkingSet64;
                privatePeak = Math.Max(privatePeak, pb); wsPeak = Math.Max(wsPeak, ws); samples++;
                var sample = new { elapsedMs = elapsed.ElapsedMilliseconds, phase, privateBytes = pb, osPeakWorkingSetBytes = ws };
                journal.WriteLine(JsonSerializer.Serialize(sample));
                if (samples % 20 == 0) journal.Flush();
                if (pb > Limit || ws > Limit || elapsed.Elapsed.TotalSeconds > 400)
                {
                    stop = true;
                    Write(pass + "-STOP.json", sample);
                    lock (ProcessLock) if (!target.HasExited) target.Kill();
                    break;
                }
                Thread.Sleep(50);
            }
        }
        target.WaitForExit();
        Write(pass + "-exit.json", new { target.Id, target.ExitCode, stop, samples, peakPrivateBytes = privatePeak, osPeakWorkingSetBytes = wsPeak });
    }
}
