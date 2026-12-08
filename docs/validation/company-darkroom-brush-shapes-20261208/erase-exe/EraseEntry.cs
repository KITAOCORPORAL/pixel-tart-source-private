using System.IO;
using System.Text.Json;
using System.Windows.Automation;

internal static class EraseEntry
{
    [STAThread]
    static int Main(string[] args) => Driver.EraseMain(args);
}

internal static partial class Driver
{
    private static void SaveHistoryResult(string buttonId, string expectedFile, string outputFile)
    {
        var expected = JsonSerializer.Deserialize<ColorState>(File.ReadAllText(P(expectedFile)));
        var button = Visible(buttonId, ControlType.Button);
        // Unlike the native folder picker, this command has no modal UI. Complete its
        // Invoke call before Save, then wait for the requested revision on disk.
        ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        Save();
        Until(() => JsonSerializer.Serialize(State()) == JsonSerializer.Serialize(expected),
              $"{buttonId} persisted the wrong revision", 15);
        Write(outputFile, State());
    }

    public static int EraseMain(string[] args)
    {
        root = Path.GetFullPath(args[0]);
        executable = Path.GetFullPath(args[1]);
        SetThreadDpiAwarenessContext(-4);
        desktop = GetThreadDesktop(GetCurrentThreadId());
        var input = OpenInputDesktop(0, false, 1);
        var name = DesktopName(desktop);
        bool isolated = input != 0 && name != DesktopName(input) && name.StartsWith("KitaoQA_") && name == Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP");
        if (input != 0) CloseDesktop(input);
        if (!isolated) return 4;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(P("SHAPES.json")));
            var spec = json.RootElement;
            var shape = spec.GetProperty("cases").EnumerateArray().Single(c => c.GetProperty("name").GetString() == "local-erase");
            int width = spec.GetProperty("width").GetInt32(), height = spec.GetProperty("height").GetInt32();
            Seed();
            var controls = Start("controls", executable);
            try
            {
                Bind("controls");
                Ensure(Title(own).Contains("完整范围诊断预览"), "Unexpected application shell");
                Ensure(SetWindowPos(own, 0, -12, -12, 0, 0, 0x1 | 0x4 | 0x10), "position own private window");
                ExportControl("zero");
                if (Vis("打开参数面板", ControlType.Button) is not null) InvokeVis("打开参数面板", ControlType.Button);
                Exposure(spec.GetProperty("exposureEv").GetDouble());
                Save();
                Ensure(State().Mask is null && State().Exposure == spec.GetProperty("exposureEv").GetDouble(), "Expected nonzero exposure without strokes");
                ExportControl("global");
                End();
            }
            finally {QuitOwned(controls);}
            var painting = Start("paint", executable);
            try
            {
                Bind("paint");
                Ensure(SetWindowPos(own, 0, -12, -12, 0, 0, 0x1 | 0x4 | 0x10), "position paint window");
                InvokeVis("适应", ControlType.Button);
                EnterBrush();
                Thread.Sleep(1000);
                for (int i = 0; i < 2; i++)
                {
                    var gesture = shape.GetProperty("strokes")[i];
                    var points = gesture.GetProperty("points").Deserialize<int[][]>()!;
                    if (Gui().capture != 0) {FocusOn(Visible("前后对比", ControlType.Button)); Tap(0x1B); Thread.Sleep(250); EnterBrush();}
                    if (i == 1) {FocusOn(Visible("前后对比", ControlType.Button)); Tap(0x58); Log("photo-page X shortcut for erase");}
                    var view = PhysicalViewport();
                    double scale = Math.Min(view.Width / width, view.Height / height);
                    double left = view.Left + (view.Width - width * scale) / 2, top = view.Top + (view.Height - height * scale) / 2;
                    var path = points.Select(p => Pt(left + (p[0] + .5) * scale, top + (p[1] + .5) * scale)).ToArray();
                    MouseMsg(0x200, 0, path[0]);
                    Ensure(Gui().capture == 0, "pre-existing capture " + Cls(Gui().capture) + " " + Title(Gui().capture));
                    MouseMsg(0x201, 1, path[0]);
                    Ensure(Gui().capture == own, "product did not capture");
                    foreach (var point in path.Skip(1)) MouseMsg(0x200, 1, point);
                    MouseMsg(0x202, 0, path[^1]);
                    Ensure(Gui().capture == 0, "capture was not released");
                    Save();
                    var state = State();
                    Write(i == 0 ? "paint-only.json" : "erased.json", state);
                    Ensure(state.Mask?.Strokes.Count == i + 1, "Unexpected stroke count after UI gesture");
                    var stroke = state.Mask!.Strokes[i];
                    Ensure(stroke.Points.Count == points.Length && stroke.Erase == gesture.GetProperty("erase").GetBoolean(), "Saved stroke mode or point count differs");
                    for (int j = 0; j < points.Length; j++)
                        Ensure(Math.Abs(stroke.Points[j].X * width - .5 - points[j][0]) <= 1.5 && Math.Abs(stroke.Points[j].Y * height - .5 - points[j][1]) <= 1.5, "Saved coordinates differ from directed input");

                }
                SaveHistoryResult("PhotoUndo", "paint-only.json", "undo.json");
                ExportControl("paint-only");
                SaveHistoryResult("PhotoRedo", "erased.json", "redo.json");
                ExportControl("erased");
                End();
            }
            finally {QuitOwned(painting);}
            var restarted = Start("reopen", executable);
            try
            {
                Bind("reopen"); Save(); Write("reopen.json", State()); ExportControl("reopen"); End();
            }
            finally {QuitOwned(restarted);}
            return 0;
        }
        catch (Exception e) {Log(e.ToString()); return 1;}
    }
}
