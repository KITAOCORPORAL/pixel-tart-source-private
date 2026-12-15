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
    [DllImport("user32.dll", EntryPoint = "GetUserObjectInformationW")]
    private static extern bool GetDesktopInputState(nint handle, int index, out int receivesInput, int size, out int needed);
    private const int UoiIo = 6;
    private static bool Strict => Environment.GetEnvironmentVariable("GUANGJING_INTERACTION_STRICT") == "1";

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
        var name = DesktopName(desktop);
        var isolated = name.StartsWith("KitaoQA_", StringComparison.Ordinal)
            && name == Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")
            && GetDesktopInputState(desktop, UoiIo, out var receivesInput, sizeof(int), out _)
            && receivesInput == 0;
        if (!isolated)
        {
            Log($"Private desktop required: current={name}, expected={Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")}.");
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

    private static JsonElement Snapshot(double value)
    {
        var id = Guid.NewGuid().ToString("N");
        File.WriteAllText(P("frame-request.tmp"), id);
        File.Move(P("frame-request.tmp"), P("frame-request.txt"), true);
        JsonElement result = default;
        Until(() =>
        {
            try { result = Read(P("settled-frame.json")); }
            catch (IOException) { return false; }
            return result.GetProperty("id").GetString() == id && Math.Abs(result.GetProperty("value").GetDouble() - value) < .001;
        }, "settled drawing at requested value", 35);
        return result;
    }

    private static (AutomationElement Slider, JsonElement Anchor) LocateThumb()
    {
        AutomationElement slider = null!;
        JsonElement anchor = default;
        var nextScroll = TimeSpan.Zero;
        var time = Stopwatch.StartNew();
        Until(() =>
        {
            try
            {
                slider = Find(e => Name(e, ExposureId))!;
                if (slider is null) return false;
                anchor = Read(P("thumb.json"));
                if (!slider.Current.IsOffscreen && anchor.GetProperty("onExpectedThumb").GetBoolean()) return true;
                if (time.Elapsed < nextScroll) return false;
                nextScroll = time.Elapsed + TimeSpan.FromMilliseconds(300);
                var y = anchor.GetProperty("y").GetDouble();
                var top = anchor.GetProperty("scrollTop");
                var bottom = anchor.GetProperty("scrollBottom");
                if (top.ValueKind == JsonValueKind.Number && bottom.ValueKind == JsonValueKind.Number
                    && (y <= top.GetDouble() || y >= bottom.GetDouble()))
                {
                    for (var parent = TreeWalker.RawViewWalker.GetParent(slider); parent is not null;
                         parent = TreeWalker.RawViewWalker.GetParent(parent))
                    {
                        if (parent.TryGetCurrentPattern(ScrollPattern.Pattern, out var pattern)
                            && pattern is ScrollPattern scroll && scroll.Current.VerticallyScrollable)
                        {
                            var scrollable = anchor.GetProperty("scrollableHeight");
                            if (scrollable.ValueKind == JsonValueKind.Number && scrollable.GetDouble() > 0)
                            {
                                var center = (top.GetDouble() + bottom.GetDouble()) / 2;
                                var percent = Math.Clamp(scroll.Current.VerticalScrollPercent + 100 * (y - center) / scrollable.GetDouble(), 0, 100);
                                scroll.SetScrollPercent(ScrollPattern.NoScroll, percent);
                                Log($"Scrolled slider into viewport from Y={y:F1} to viewport center; requested {percent:F1}%.");
                            }
                            else scroll.Scroll(ScrollAmount.NoAmount, y >= bottom.GetDouble() ? ScrollAmount.LargeIncrement : ScrollAmount.LargeDecrement);
                            return false;
                        }
                    }
                }
                if (slider.TryGetCurrentPattern(ScrollItemPattern.Pattern, out var item))
                    ((ScrollItemPattern)item).ScrollIntoView();
                else slider.SetFocus();
            }
            catch (IOException) { }
            catch (ElementNotAvailableException) { }
            return false;
        }, "visible slider thumb at the pointer coordinates", 35);
        return (slider, anchor);
    }

    private static void Run(int gestureCount)
    {
        Mark("show normal tool panel");
        Click("文件与编辑操作");
        Click("所有现有调整工具");
        var (slider, anchor) = LocateThumb();
        if (Environment.GetEnvironmentVariable("GUANGJING_INTERACTION_VERIFY") == "1")
        {
            var savedValue = Read(P("saved.json")).GetProperty("finalValue").GetDouble();
            var currentValue = ((RangeValuePattern)slider.GetCurrentPattern(RangeValuePattern.Pattern)).Current.Value;
            if (Math.Abs(currentValue - savedValue) > .00001) throw new InvalidDataException("Reopened parameter differs from saved value");
            if (Strict)
            {
                var expected = Read(P("drag-evidence/gesture-checks.json")).EnumerateArray().Last().GetProperty("afterFrame");
                var actual = Snapshot(currentValue);
                foreach (var key in new[] { "target", "variant", "width", "height", "pixelHash", "matched" })
                    if (expected.GetProperty(key).GetRawText() != actual.GetProperty(key).GetRawText())
                        throw new InvalidDataException($"Reopened drawing differs: {key}.");
                Write("reopened.json", new { expected = savedValue, actual = currentValue, slider = ExposureId, frame = actual, passed = true });
            }
            else Write("reopened.json", new { expected=savedValue,actual=currentValue,slider=ExposureId,passed=true });
            return;
        }
        var window = (nint)anchor.GetProperty("hwnd").GetInt64();
        var thread = GetWindowThreadProcessId(window, out var process);
        if (process != app.Id || GetThreadDesktop(thread) != desktop)
            throw new InvalidOperationException("Slider HWND has different ownership.");
        if (!AttachThreadInput(GetCurrentThreadId(), thread, true)) throw new InvalidOperationException("Cannot attach private input queue.");
        try { SetForegroundWindow(window); SetActiveWindow(window); SetFocus(window); slider.SetFocus(); }
        finally { AttachThreadInput(GetCurrentThreadId(), thread, false); }

        if (!SetWindowPos(window, 0, -12, -12, 0, 0, 0x1 | 0x4 | 0x10)) throw new IOException("Cannot position private window.");
        var range = (RangeValuePattern)slider.GetCurrentPattern(RangeValuePattern.Pattern);
        var initial = ExposureId.EndsWith("exposure") ? .125 : 0;
        if (Math.Abs(range.Current.Value - initial) >= .001) range.SetValue(initial);
        Until(() => Math.Abs(Read(P("thumb.json")).GetProperty("value").GetDouble() - initial) < .001, "visible initial exposure", 15);
        Until(() => Read(P("thumb.json")).GetProperty("settled").ValueKind == JsonValueKind.True, "initial drawing quiescence", 30);
        Thread.Sleep(150);
        var origin = new Point();
        if (!ClientToScreen(window, ref origin)) throw new IOException("Cannot map private window origin.");
        var sliderBounds = slider.Current.BoundingRectangle;
        Write("input-window.json", new { origin.X, origin.Y, bounds = sliderBounds.ToString(), anchor });
        using var inputs = new StreamWriter(P("input.jsonl")) { AutoFlush = true };
        var checks = new List<object>();
        void Mouse(int gesture, uint message, int buttons, int x, int y)
        {
            if (GetWindowThreadProcessId(window, out var pid) != thread || pid != app.Id || GetThreadDesktop(thread) != desktop)
                throw new InvalidOperationException("Mouse target changed.");
            var ticks = Stopwatch.GetTimestamp();
            if (!PostMessage(window, message, buttons, unchecked((nint)((ushort)(x - origin.X) | ((uint)(ushort)(y - origin.Y) << 16)))))
                throw new IOException("Cannot post directed mouse input.");
            inputs.WriteLine(JsonSerializer.Serialize(new { gesture, message, buttons, x, y, ticks }));
        }

        for (var gesture = 0; gesture < gestureCount; gesture++)
        {
            Mark($"gesture {gesture}");
            (slider, anchor) = LocateThumb();
            var before = anchor.GetProperty("value").GetDouble();
            JsonElement beforeFrame = default;
            if (Strict)
            {
                beforeFrame = Snapshot(before);
                (slider, anchor) = LocateThumb();
                if (Math.Abs(anchor.GetProperty("value").GetDouble() - before) >= .001)
                    throw new InvalidDataException("Slider value changed while preparing the gesture.");
            }
            origin = new Point();
            if ((nint)anchor.GetProperty("hwnd").GetInt64() != window || !ClientToScreen(window, ref origin))
                throw new InvalidOperationException("Slider window changed.");
            range = (RangeValuePattern)slider.GetCurrentPattern(RangeValuePattern.Pattern);
            var x = (int)Math.Round(anchor.GetProperty("x").GetDouble());
            var y = (int)Math.Round(anchor.GetProperty("y").GetDouble());
            var width = anchor.GetProperty("right").GetDouble() - anchor.GetProperty("left").GetDouble();
            var displacement = (int)Math.Round(width * .24) * (gesture % 2 == 0 ? 1 : -1);
            var gestureStart = Stopwatch.GetTimestamp();
            if (!AttachThreadInput(GetCurrentThreadId(), thread, true)) throw new IOException("Cannot attach private mouse queue.");
            var state = new byte[256];
            try
            {
                if (!GetKeyboardState(state)) throw new IOException("Cannot read private button state.");
                Mouse(gesture, 0x200, 0, x, y);
                Thread.Sleep(50);
                var pressed = (byte[])state.Clone();
                pressed[1] = 0x80;
                if (!SetKeyboardState(pressed)) throw new IOException("Cannot hold private left mouse button.");
                Mouse(gesture, 0x201, 1, x, y);
                Thread.Sleep(45);
                for (int step = 1; step <= 14; step++)
                {
                    Mouse(gesture, 0x200, 1, x + displacement * step / 14, y);
                    Thread.Sleep(35);
                }
                // Keep the final coordinates stationary before delivering mouse-up.
                Mouse(gesture, 0x200, 1, x + displacement, y);
                Thread.Sleep(35);
                Mouse(gesture, 0x202, 0, x + displacement, y);
                Thread.Sleep(150);
            }
            finally
            {
                SetKeyboardState(state);
                AttachThreadInput(GetCurrentThreadId(), thread, false);
            }
            var final = range.Current.Value;
            if (Math.Abs(final - before) < .03) throw new InvalidDataException($"Directed drag did not change exposure {before} → {final}.");
            Until(() => Read(P("thumb.json")).GetProperty("settled").ValueKind == JsonValueKind.True, "gesture drawing quiescence", 30);
            Thread.Sleep(150);
            if (Strict)
            {
                var afterFrame = Snapshot(final);
                using var observed = new FileStream(P("drawing.jsonl"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(observed);
                var events = new List<JsonElement>();
                while (reader.ReadLine() is { } line)
                {
                    try
                    {
                        using var entry = JsonDocument.Parse(line);
                        if (entry.RootElement.GetProperty("ticks").GetInt64() >= gestureStart) events.Add(entry.RootElement.Clone());
                    }
                    catch (JsonException) when (reader.EndOfStream) { }
                }
                JsonElement[] ByKind(string kind) => events.Where(e => e.GetProperty("kind").GetString() == kind).ToArray();
                var starts = ByKind("drag-start");
                var ends = ByKind("drag-end");
                var nativeDown = ByKind("native-button").Where(e => e.GetProperty("data").GetProperty("message").GetInt32() == 0x201).ToArray();
                var leftUp = ByKind("mouse-up").Where(e => e.GetProperty("data").GetProperty("button").GetString() == "Left").ToArray();
                var dragOk = starts.Length == 1 && ends.Length == 1 && nativeDown.Length == 1 && leftUp.Length == 1
                    && nativeDown[0].GetProperty("data").GetProperty("onExpectedThumb").GetBoolean()
                    && Math.Abs(starts[0].GetProperty("data").GetProperty("value").GetDouble() - before) < .001
                    && !ends[0].GetProperty("data").GetProperty("Canceled").GetBoolean()
                    && Math.Abs(ends[0].GetProperty("data").GetProperty("value").GetDouble() - final) < .001;
                var samePhoto = new[] { "target", "variant", "width", "height" }.All(key =>
                    beforeFrame.GetProperty(key).GetRawText() == afterFrame.GetProperty(key).GetRawText());
                checks.Add(new { gesture, before, final, anchor, dragOk, beforeFrame, afterFrame,
                    pixelsChanged = beforeFrame.GetProperty("pixelHash").GetString() != afterFrame.GetProperty("pixelHash").GetString(),
                    observedDuringDrag = dragOk ? ByKind("draw").Count(e =>
                        e.GetProperty("ticks").GetInt64() >= starts[0].GetProperty("ticks").GetInt64()
                        && e.GetProperty("ticks").GetInt64() < ends[0].GetProperty("ticks").GetInt64()) : 0 });
                Write("gesture-checks.json", checks);
                if (!dragOk) throw new InvalidDataException($"Gesture {gesture} did not complete a verified drag on the expected thumb.");
                if (!samePhoto) throw new InvalidDataException($"Gesture {gesture} changed the active preview identity or dimensions.");
            }
        }

        Mark("save final exposure recipe");
        var saved = File.GetLastWriteTimeUtc(work);
        var finalValue = range.Current.Value;
        Click("PhotoExport");
        Click("保存项目 / 重试保存");
        Until(() => File.GetLastWriteTimeUtc(work) > saved, "saved recipe", 35);
        var project = Read(work);
        var target = project.GetProperty("targets").EnumerateArray().Single(t => t.GetProperty("id").GetGuid() == project.GetProperty("activeTargetId").GetGuid());
        var variant = target.GetProperty("editVersions").EnumerateArray().Single(v => v.GetProperty("id").GetGuid() == target.GetProperty("activeEditVersionId").GetGuid());
        var exposure = variant.GetProperty("stack").GetProperty("nodes").EnumerateArray()
            .Select(n => n.GetProperty("numericParameters")).Single(p => p.TryGetProperty(ExposureId.Split("-")[^1], out _)).GetProperty(ExposureId.Split("-")[^1]).GetDouble();
        Write("saved.json", new { path = target.GetProperty("path").GetString(), targetId = target.GetProperty("id").GetGuid(),
            variantId = variant.GetProperty("id").GetGuid(), exposure, finalValue });
        if (Math.Abs(exposure - finalValue) > .00001) throw new InvalidDataException("Saved exposure differs from the settled slider.");
    }
}
