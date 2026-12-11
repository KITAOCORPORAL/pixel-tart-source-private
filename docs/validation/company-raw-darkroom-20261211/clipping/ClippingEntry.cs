using System.IO;
using System.Text.Json;
using System.Windows.Automation;

internal static class ClippingEntry
{
    [STAThread] static int Main(string[] args) => Driver.ClippingMain(args);
}

internal static partial class Driver
{
    public static int ClippingMain(string[] args)
    {
        root = Path.GetFullPath(args[0]); executable = Path.GetFullPath(args[1]); work = P("project.ptstudio.json");
        desktop = GetThreadDesktop(GetCurrentThreadId());
        var input = OpenInputDesktop(0, false, 1);
        bool isolated = DesktopName(desktop) != DesktopName(input) && DesktopName(desktop).StartsWith("KitaoQA_") &&
            DesktopName(desktop) == Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP");
        if (input != 0) CloseDesktop(input);
        if (!isolated) { Log("Private desktop identity did not match the generated desktop."); return 4; }
        if (!RunPass("import", false, ImportPortrait)) return 1;
        return RunPass("portrait", true, Portrait) ? 0 : 1;
    }

    static void ImportPortrait()
    {
        Wait(e => !e.Current.IsOffscreen && e.Current.ControlType == ControlType.Button, "normal window", 40);
        Shortcut('N', true);
        VisibleName("添加照片来源目录", ControlType.Button);
        Press("4  输出交付");
        var field = VisibleName("ProjectNameInput", ControlType.Edit);
        ((ValuePattern)field.GetCurrentPattern(ValuePattern.Pattern)).SetValue("暗室烛光人像输出裁切");
        Press("1  来源与索引"); Press("添加照片来源目录"); Folder(P("sources")); Press("ScanButton");
        VisibleName("拖入选片文件或粘贴编号", ControlType.Text);
        if (Find(e => Name(e,"WorkflowEditIndexedPhotos") && !e.Current.IsOffscreen) == null) Click("1  来源与索引");
        Press("WorkflowEditIndexedPhotos"); VisibleName("PhotoStrip", ControlType.List);
        Until(() => UpperCards().Length == 1, "one indexed portrait");
        UpperSave("imported", d => d.GetProperty("targets").GetArrayLength() == 1);
        Click("复制 F3"); EditMenuChoice("变体与历史"); Click("设主变体"); EditMenuChoice("所有现有调整工具");
        var slider = Wait(e => Name(e,"CompactStudioSlider-BasicTone-exposure") && e.Current.IsEnabled,"exposure slider");
        var ev = (RangeValuePattern)slider.GetCurrentPattern(RangeValuePattern.Pattern);
        ev.SetValue(3.0);
        Until(() => ev.Current.Value == 3.0, "exposure +3 EV");
        UpperSave("before-alt", d => ActiveVersion(d.GetProperty("targets")[0]).GetRawText().Contains("exposure"));
        if (!Doc(work).GetProperty("targets")[0].GetProperty("selected").GetBoolean())
            throw new InvalidDataException("The imported portrait is not selected for export.");
        DeliveryExport("before-export", false);
    }

    static void Portrait()
    {
        VisibleName("PhotoStrip",ControlType.List);
        EditMenuChoice("所有现有调整工具");
        var slider = Wait(e => Name(e,"CompactStudioSlider-BasicTone-exposure") && e.Current.IsEnabled,"reopened exposure slider");
        var ev = (RangeValuePattern)slider.GetCurrentPattern(RangeValuePattern.Pattern);
        if (ev.Current.Value != 3.0) throw new InvalidDataException("Saved portrait exposure changed on reopen.");
        slider.SetFocus();
        var normal = PortraitCapture("normal");

        var h = Windows().Single(w => AutomationElement.FromHandle(w).FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.AutomationIdProperty, "PhotoExport")) != null);
        var thread = GetWindowThreadProcessId(h, out var pid);
        if (pid != app.Id || !AttachThreadInput(GetCurrentThreadId(),thread,true)) throw new InvalidOperationException("private keyboard queue");
        var previous = new byte[256]; GetKeyboardState(previous);
        void Alt(bool down)
        {
            var keys = (byte[])previous.Clone(); keys[0x12] = keys[0xA4] = down ? (byte)0x80 : (byte)0;
            if (!SetKeyboardState(keys)) throw new InvalidOperationException("modifier state");
            uint flags = (MapVirtualKey(0x12,0) << 16) | 1 | (down ? 0x20000000u : 0xE0000000u);
            if (!PostMessage(h,down ? 0x104u : 0x105u,0x12,unchecked((nint)(int)flags))) throw new IOException("Alt input failed");
        }
        try
        {
            SetForegroundWindow(h); SetFocus(h); slider.SetFocus();
            Alt(true); VisibleName("sRGB 输出裁切 · 亮端实色，暗端条纹 · 颜色表示到达端点的 RGB 通道");
            var warning = PortraitCapture("warning");
            Alt(false);
            Until(() => Find(e => !e.Current.IsOffscreen && e.Current.Name.StartsWith("sRGB 输出裁切 ·")) == null, "Alt release restores view");
            var restored = PortraitCapture("restored");
            slider.SetFocus(); Alt(true); VisibleName("sRGB 输出裁切 · 亮端实色，暗端条纹 · 颜色表示到达端点的 RGB 通道");
            InvokeVisibleId("PhotoExport", ControlType.Button); Click("导出主变体…");
            VisibleName("导出 · 当前处理链",ControlType.Window);
            var deactivated = PortraitCapture("deactivated");
            Alt(false); Click("取消");
            Write("frames.json", new {normal,warning,restored,deactivated,ev=ev.Current.Value});
        }
        finally { Alt(false); SetKeyboardState(previous); AttachThreadInput(GetCurrentThreadId(),thread,false); }
        UpperSave("after-alt", d => ActiveVersion(d.GetProperty("targets")[0]).GetRawText().Contains("exposure"));
        DeliveryExport("after-export", false);
    }

    static string PortraitCapture(string stage)
    {
        var snapshot = ObservePhoto("texture-after-" + stage);
        var file = snapshot.GetProperty("composition").GetProperty("darkroom").GetProperty("file").GetString()!;
        File.Copy(P("composition/" + file), P(stage + ".png"));
        return stage + ".png";
    }

    static void EditMenuChoice(string name)
    {
        if (Find(e => Name(e,name) && e.Current.ControlType == ControlType.MenuItem && !e.Current.IsOffscreen) == null)
            Click("文件与编辑操作");
        var item = VisibleName(name,ControlType.MenuItem);
        ((InvokePattern)item.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    }
}
