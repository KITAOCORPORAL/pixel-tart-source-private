using System.IO;
using System.Text.Json;
using System.Windows.Automation;

// Replays a saved source-coordinate path. All edits, exports and closes
// after the empty fixture is seeded use the ordinary application's window.
internal static class ShapeEntry
{
    [STAThread]
    static int Main(string[] args) => Driver.ShapeMain(args);
}

internal static partial class Driver
{
    public static int ShapeMain(string[] args)
    {
        root = Path.GetFullPath(args[0]);
        executable = Path.GetFullPath(args[1]);
        SetThreadDpiAwarenessContext(-4);
        desktop = GetThreadDesktop(GetCurrentThreadId());
        var input = OpenInputDesktop(0, false, 1);
        var privateName = DesktopName(desktop);
        bool isolated = input != 0 && privateName != DesktopName(input) && privateName.StartsWith("KitaoQA_") &&
                        privateName == Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP");
        if (input != 0) CloseDesktop(input);
        if (!isolated) return 4;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(P("SHAPES.json")));
            var spec = json.RootElement;
            var shape = spec.GetProperty("cases").EnumerateArray().Single(c => c.GetProperty("name").GetString() == "collar");
            var points = shape.GetProperty("strokes")[0].GetProperty("points").Deserialize<int[][]>()!;
            Seed();
            var controls = Start("controls", executable);
            try
            {
                Bind("controls");
                Ensure(SetWindowPos(own, 0, -12, -12, 0, 0, 0x1 | 0x4 | 0x10), "position own private window");
                ExportControl("zero");
                if (Vis("打开参数面板", ControlType.Button) is not null) InvokeVis("打开参数面板", ControlType.Button);
                Exposure(spec.GetProperty("exposureEv").GetDouble());
                Save();
                var before = State();
                Write("before-" + phaseTag + ".json", before);
                Ensure(before.Mask == null && Math.Abs(before.Exposure - 1.4) < 0.00001, "no-mask global control");
                ExportControl("global");
                End();
            }
            finally { QuitOwned(controls); }
            var painting = Start("paint", executable);
            try
            {
                Bind("paint");
                var before = State();
                Write("before-" + phaseTag + ".json", before);
                Ensure(SetWindowPos(own, 0, -12, -12, 0, 0, 0x1 | 0x4 | 0x10), "position own private window");
                InvokeVis("适应", ControlType.Button);
                EnterBrush();
                Thread.Sleep(1000);
                var view = PhysicalViewport();
                int height = spec.GetProperty("height").GetInt32(), width = spec.GetProperty("width").GetInt32();
                double scale = Math.Min(view.Width / width, view.Height / height);
                double left = view.Left + (view.Width - width * scale) / 2, top = view.Top + (view.Height - height * scale) / 2;
                var path = points.Select(p => Pt(left + (p[0] + .5) * scale, top + (p[1] + .5) * scale)).ToArray();
                if (Gui().capture != 0)
                {
                    FocusOn(Visible("前后对比", ControlType.Button));
                    Tap(0x1B);
                    Thread.Sleep(250);
                    EnterBrush();
                }
                MouseMsg(0x200, 0, path[0]);
                Ensure(Gui().capture == 0, "pre-existing capture " + Cls(Gui().capture) + " " + Title(Gui().capture));
                MouseMsg(0x201, 1, path[0]);
                Ensure(Gui().capture == own, "product did not capture the first point");
                foreach (var point in path.Skip(1)) MouseMsg(0x200, 1, point);
                MouseMsg(0x202, 0, path[^1]);
                Ensure(Gui().capture == 0, "capture was not released");
                Save();
                var after = State();
                Write("painted-state.json", after);
                var stroke = after.Mask!.Strokes.Single();
                var specBrush = spec.GetProperty("brush");
                Ensure(!stroke.Erase && stroke.Radius == specBrush.GetProperty("radius").GetDouble() &&
                       stroke.Feather == specBrush.GetProperty("feather").GetDouble() && stroke.Flow == specBrush.GetProperty("flow").GetDouble() &&
                       stroke.Density == specBrush.GetProperty("density").GetDouble(), "persisted brush differs from fixed specification");
                Ensure(stroke.Points.Count == points.Length, "unexpected number of saved points");
                var errors = stroke.Points.Select((p, i) => new[] {p.X * width - .5 - points[i][0], p.Y * height - .5 - points[i][1]}).ToArray();
                Write("pointer.json", new {selectedCase="collar", windowDpi=GetDpiForWindow(own), scale, intended=points, errorsSourcePixels=errors, input="directed mouse messages on isolated desktop", capturedAfterDown=true, releasedAfterUp=true});
                Ensure(errors.All(e => e.All(v => Math.Abs(v) <= 1.5)), "saved points differ by more than 1.5 source pixels");

                InvokeVis("PhotoUndo", ControlType.Button);
                Thread.Sleep(400);
                Save();
                Until(() => JsonSerializer.Serialize(State()) == JsonSerializer.Serialize(before), "persisted undo did not restore original exposure, mask, variant and source", 10);
                Write("undo-state.json", State());
                InvokeVis("PhotoRedo", ControlType.Button);
                Thread.Sleep(400);
                Save();
                Until(() => JsonSerializer.Serialize(State()) == JsonSerializer.Serialize(after), "persisted redo differs", 10);
                Write("redo-state.json", State());
                ExportControl("painted");
                End();
            }
            finally { QuitOwned(painting); }
            var restarted = Start("reopen", executable);
            try
            {
                Bind("reopen");
                Save();
                var after = State();
                Ensure(JsonSerializer.Serialize(after) == JsonSerializer.Serialize(JsonSerializer.Deserialize<ColorState>(File.ReadAllText(P("painted-state.json")))), "saved state changed on restart");
                Write("reopen-state.json", after);
                ExportControl("reopen");
                End();
            }
            finally { QuitOwned(restarted); }
            return 0;
        }
        catch (Exception e) { Log(e.ToString()); return 1; }
    }
}
