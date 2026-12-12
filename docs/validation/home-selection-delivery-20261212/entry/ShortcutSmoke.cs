using System.Diagnostics;
using Microsoft.Win32.SafeHandles;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;

internal static class ShortcutSmoke
{
    private delegate bool Visit(nint hwnd, nint value);
    [DllImport("user32")] private static extern nint GetThreadDesktop(uint thread);
    [DllImport("kernel32")] private static extern uint GetCurrentThreadId();
    [DllImport("user32", EntryPoint = "GetUserObjectInformationW", ExactSpelling = true, SetLastError = true)]
    private static extern bool GetDesktopFlag(nint handle, int index, out int value, int bytes, out int used);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool GetUserObjectInformation(nint handle, int index, StringBuilder buffer, int bytes, out int used);
    [DllImport("user32")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] private static extern bool EnumDesktopWindows(nint desktop, Visit action, nint argument);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint window, out int pid);

    [DllImport("kernel32", SetLastError = true)] private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32", SetLastError = true)] private static extern uint WaitForSingleObject(SafeProcessHandle process, uint milliseconds);
    [DllImport("kernel32", SetLastError = true)] private static extern bool GetExitCodeProcess(SafeProcessHandle process, out uint exitCode);
    private static uint Exit(SafeProcessHandle process)
    {
        Check(WaitForSingleObject(process, 45000) == 0, "process did not exit");
        Check(GetExitCodeProcess(process, out var code), "failed to read process exit code");
        return code;
    }
    private static JsonElement LiveIdentity(int pid, double created, string app, string entry)
    {
        var info = new ProcessStartInfo(Environment.GetEnvironmentVariable("KITAO_QA_PYTHON") ?? "python") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var arg in new[] { "-B", Path.Combine(AppContext.BaseDirectory, "live_identity.py"), pid.ToString(), created.ToString("R", CultureInfo.InvariantCulture), app, entry }) info.ArgumentList.Add(arg);
        using var verifier = Process.Start(info)!;
        string result = verifier.StandardOutput.ReadToEnd(), error = verifier.StandardError.ReadToEnd();
        verifier.WaitForExit();
        Check(verifier.ExitCode == 0, error);
        using var doc = JsonDocument.Parse(result);
        return doc.RootElement.Clone();
    }
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static void Check(bool ok, string detail) { if (!ok) throw new InvalidDataException(detail); }
    private static void Until(Func<bool> ready, string detail, int seconds = 45)
    {
        var deadline = Stopwatch.StartNew();
        do { if (ready()) return; Thread.Sleep(150); } while (deadline.Elapsed.TotalSeconds < seconds);
        throw new TimeoutException(detail);
    }
    private static string DesktopName(nint desktop)
    {
        var name = new StringBuilder(256);
        Check(desktop != 0 && GetUserObjectInformation(desktop, 2, name, 512, out _), "desktop name unavailable");
        return name.ToString();
    }
    private static nint RequirePrivateDesktop()
    {
        var current = GetThreadDesktop(GetCurrentThreadId());
        var name = DesktopName(current);
        // UOI_IO reports whether this specific desktop receives user input. It also works
        // when the lock screen prevents opening the session's active input desktop.
        Check(name.StartsWith("KitaoQA_", StringComparison.Ordinal) && name == Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP") &&
              GetDesktopFlag(current, 6, out var input, sizeof(int), out _) && input == 0, "not a non-input QA desktop");
        return current;
    }

    private static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexStringLower(SHA256.HashData(file)); }
    private static JsonElement Read(string path) { using var doc = JsonDocument.Parse(File.ReadAllBytes(path)); return doc.RootElement.Clone(); }
    private static nint PhotoWindow(nint desktop, int expectedPid)
    {
        nint photo = 0;
        EnumDesktopWindows(desktop, (h, _) => {
            if (!IsWindowVisible(h) || GetWindowThreadProcessId(h, out var pid) == 0 || pid != expectedPid) return true;
            try { if (ById(AutomationElement.FromHandle(h), "PhotoStrip") is not null) photo = h; }
            catch (ElementNotAvailableException) { }
            return photo == 0;
        }, 0);
        return photo;
    }
    private static AutomationElement? ById(AutomationElement ancestor, string id) => ancestor.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));
    private static AutomationElement[] Rows(AutomationElement strip) => strip.FindAll(TreeScope.Children,
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem)).Cast<AutomationElement>().ToArray();
    private static bool Marked(AutomationElement row) => row.FindAll(TreeScope.Descendants,
        new PropertyCondition(AutomationElement.AutomationIdProperty,"PhotoCustomerConfirmedBadge")).Cast<AutomationElement>()
        .Any(el => !el.Current.IsOffscreen && el.Current.Name == "客户已确认");
    private static void OpenLink(string path)
    {
        Check(File.Exists(path) && Path.GetExtension(path).Equals(".lnk", StringComparison.OrdinalIgnoreCase),"expected actual desktop shortcut");
        // UseShellExecute calls the Windows ShellExecuteEx open verb on the .lnk itself.
        using var launcher = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "open", ErrorDialog = false });
    }
    private static Process Owned(int pid, double created, string expectedPath)
    {
        var p = Process.GetProcessById(pid);
        var started = (p.StartTime.ToUniversalTime() - DateTime.UnixEpoch).TotalSeconds;
        Check(!p.HasExited && Math.Abs(created - started) < .02 && string.Equals(Path.GetFullPath(p.MainModule!.FileName!),Path.GetFullPath(expectedPath),StringComparison.OrdinalIgnoreCase), "service or program creation identity mismatch");
        return p;
    }
    private static void ClosePhotoWindow(nint window)
    {
        var scope = AutomationElement.FromHandle(window);
        var button = scope.FindAll(TreeScope.Descendants,new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),new PropertyCondition(AutomationElement.NameProperty,"关闭窗口"))).Cast<AutomationElement>().First(x=>x.Current.IsEnabled && !x.Current.IsOffscreen);
        ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    }
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length != 5) return 2;
        var output=Path.GetFullPath(args[4]);
        try { Run(Path.GetFullPath(args[0]),Path.GetFullPath(args[1]),Path.GetFullPath(args[2]),Path.GetFullPath(args[3]),output); return 0; }
        catch (Exception error) { File.WriteAllText(output+".failure",error.ToString()); return 1; }
    }
    private static void Run(string link,string entry,string appPath,string servicePath,string output)
    {
        var desktop=RequirePrivateDesktop();
        string activeFile=Path.Combine(entry,"active.json"),reuseFile=Path.Combine(entry,"last-reuse.json");
        Check(!File.Exists(output) && !File.Exists(activeFile),"expected new smoke receipt and inactive candidate");
        var started=DateTime.UtcNow;
        var sessionId=Process.GetCurrentProcess().SessionId;
        var initialHash=Hash(link);
        OpenLink(link);
        Until(()=>File.Exists(activeFile),"initial launch receipt missing",90);
        var active=Read(activeFile);
        var run=active.GetProperty("run").GetString()!;
        var runPath=Path.GetFullPath(Path.Combine(entry,"runs",run));
        Check(Path.GetDirectoryName(runPath) == Path.GetFullPath(Path.Combine(entry,"runs")),"invalid run path");
        var launch=Path.Combine(runPath,"launch.json");
        Until(()=>File.Exists(launch),"missing launch receipt");
        using var app=Owned(active.GetProperty("appPid").GetInt32(),active.GetProperty("appCreated").GetDouble(),appPath);
        using var service=Owned(active.GetProperty("servicePid").GetInt32(),active.GetProperty("serviceCreated").GetDouble(),servicePath);
        var appCreated=app.StartTime.ToUniversalTime(); var serviceCreated=service.StartTime.ToUniversalTime();
        Check(app.SessionId==sessionId && service.SessionId==sessionId, "app/service were launched in another Windows session");
        Check(appCreated >= started.AddSeconds(-1) && service.StartTime.ToUniversalTime() >= started.AddSeconds(-1),"stale process reused on first launch");
        nint hwnd=0;
        Until(()=>(hwnd=PhotoWindow(desktop,app.Id))!=0,"no ordinary photo window on the private desktop",60);
        bool closeRequested=false;
        try
        {
            using var appHandle=OpenProcess(0x101000,false,app.Id);
            using var serviceHandle=OpenProcess(0x101000,false,service.Id);
            Check(!appHandle.IsInvalid && !serviceHandle.IsInvalid,"cannot open owned process handles");
            var window=AutomationElement.FromHandle(hwnd);
            var strip=ById(window,"PhotoStrip")!;
            var bIndex = 1;
            var profile = Read(Path.Combine(entry, "profile.json"));
            if (profile.TryGetProperty("rawIdentity", out var rawIdentity))
            {
                var expected = rawIdentity.GetProperty("rows").EnumerateArray().ToArray();
                var targetB = expected.Single(t => t.GetProperty("role").GetString() == "B");
                var work = Read(Path.Combine(Directory.GetParent(entry)!.FullName, profile.GetProperty("case").GetString()!, "project.ptstudio.json"));
                var targets = work.GetProperty("targets").EnumerateArray().ToArray();
                Check(targets.Length == 2, "expected two RAW targets in the opened project");
                bIndex = Array.FindIndex(targets, t => t.GetProperty("id").GetGuid() == targetB.GetProperty("targetId").GetGuid() &&
                    string.Equals(t.GetProperty("sourceHash").GetString(), targetB.GetProperty("sha256").GetString(), StringComparison.OrdinalIgnoreCase));
                Check(bIndex >= 0, "confirmed RAW B does not match the saved target identity");
            }
            AutomationElement[] rows=[];
            Until(()=>{ rows=Rows(strip);return rows.Length==2 && !Marked(rows[1-bIndex]) && Marked(rows[bIndex]); },"expected only B to have the customer confirmation badge");
            foreach (var index in new[] {0, 1})
            {
                var box = rows[index].FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox));
                Check(box != null && !box.Current.IsOffscreen &&
                    ((TogglePattern)box.GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState ==
                        (index == bIndex ? ToggleState.Off : ToggleState.On), "expected only A manually checked");
            }
            var selected=(SelectionItemPattern)rows[bIndex].GetCurrentPattern(SelectionItemPattern.Pattern);
            Check(selected.Current.IsSelected,"B is not the active filmstrip item");
            Check(ById(window,"R53HoldCompare") is {} control && !control.Current.IsOffscreen,"ordinary photo viewport is hidden");
            var reuseStart=DateTime.UtcNow;
            OpenLink(link);
            Until(()=>File.Exists(reuseFile) && File.GetLastWriteTimeUtc(reuseFile)>=reuseStart.AddMilliseconds(-100),"second link did not issue fresh reuse receipt");
            var second=Read(activeFile);
            var reuse=Read(reuseFile);
            foreach(var key in new[]{"run","appPid","appCreated","servicePid","serviceCreated"})
                Check(active.GetProperty(key).GetRawText()==second.GetProperty(key).GetRawText() && second.GetProperty(key).GetRawText()==reuse.GetProperty(key).GetRawText(),"second launch replaced the active owner");
            Check(!app.HasExited && !service.HasExited && PhotoWindow(desktop,app.Id)==hwnd,"second launch did not reuse the original window");
            var actualVersion=FileVersionInfo.GetVersionInfo(appPath).ProductVersion;

            var identity=LiveIdentity(app.Id,active.GetProperty("appCreated").GetDouble(),appPath,entry);
            ClosePhotoWindow(hwnd);closeRequested=true;
            var appExit=Exit(appHandle); var serviceExit=Exit(serviceHandle);
            Check(appExit==0,"ordinary product did not exit normally");
            var exit=Path.Combine(runPath,"exit.json"); Until(()=>File.Exists(exit) && !File.Exists(activeFile),"launcher did not retire its active run");
            var guard=Read(exit);
            Check(guard.GetProperty("appExitCode").GetInt32()==appExit && guard.GetProperty("serviceExitCode").GetInt32()==serviceExit && !guard.GetProperty("stop").GetBoolean() && guard.GetProperty("samples").GetInt32()>0 && guard.GetProperty("peakPrivateBytes").GetInt64()<2147483648L && guard.GetProperty("osPeakWorkingSetBytes").GetInt64()<2147483648L,"launcher guard or exit-code mismatch");
            Check(Hash(link)==initialHash,"shortcut changed during smoke test");
            var result=new {method="Physical desktop .lnk opened twice through Windows ShellExecuteEx in a dedicated non-input desktop; product closed using the visible window button.",entryName=Path.GetFileName(link), shortcutSha256=initialHash,run,desktopSession=sessionId,windowHandle=hwnd.ToInt64(),observedPhotoPage=true,filmstripRows=rows.Length,manualChecked="A",customerBadgeOnA=false,customerBadgeOnB=true,activeFilmstripRow="B",activeFilmstripIndex=bIndex,reuseConfirmed=true,productVersion=actualVersion,identity,guard,appPid=app.Id,appCreated=appCreated,servicePid=service.Id,serviceCreated=serviceCreated,appExitCode=appExit,serviceExitCode=serviceExit,launchSha256=Hash(launch),reuseSha256=Hash(reuseFile),exitSha256=Hash(exit),activeRetired=true};
            File.WriteAllText(output,JsonSerializer.Serialize(result,Json)+"\n");
        }
        finally { if (!closeRequested && !app.HasExited && PhotoWindow(desktop,app.Id)==hwnd) ClosePhotoWindow(hwnd); }
    }
}
