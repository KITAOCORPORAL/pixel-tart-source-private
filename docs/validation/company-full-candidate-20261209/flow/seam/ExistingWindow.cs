using System.Diagnostics;
using System.IO;
using System.Windows.Automation;

internal static class ExistingWindow
{
    [STAThread] static int Main(string[] args) => Driver.ObserveExisting(args);
}
internal static partial class Driver
{
    public static int ObserveExisting(string[] args)
    {
        root = Path.GetFullPath(args[0]);
        app = Process.GetProcessById(int.Parse(args[1]));
        if (!string.Equals(app.MainModule?.FileName, args[2], StringComparison.OrdinalIgnoreCase)) return 3;
        SetThreadDpiAwarenessContext(-4);
        desktop = GetThreadDesktop(GetCurrentThreadId());
        var input = OpenInputDesktop(0, false, 1);
        var name = DesktopName(desktop);
        bool isolated = input != 0 && name != DesktopName(input) && name == Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP") && name.StartsWith("KitaoQA_");
        if (input != 0) CloseDesktop(input);
        if (!isolated) return 4;
        try
        {
            Bind("published-bright-B");
            Ensure(SetWindowPos(own, 0, -12, -12, 0, 0, 0x1 | 0x4 | 0x10), "position private window");
            var button = Visible("前后对比", ControlType.Button);
            FocusOn(button);
            Tap(0x56);
            ModeControl("original", "原片", 0xDC);
            Thread.Sleep(500);
            ModeControl("adjusted", "仿色结果", 0xDC);
            var middle = ModeControl("middle", "左右对比", 0x57);
            Drag("to-left", middle, .5, -.015);
            Drag("to-right", middle, .002, 1.015);
            Drag("to-center", middle, .998, .5);
            ModeControl("restore-original", "原片", 0xDC);
            ModeControl("restore-adjusted", "仿色结果", 0xDC);
            return 0;
        }
        catch (Exception error) { Log(error.ToString()); return 1; }
    }
}
