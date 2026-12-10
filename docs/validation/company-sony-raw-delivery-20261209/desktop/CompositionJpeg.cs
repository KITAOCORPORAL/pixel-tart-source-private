using System.IO;
using System.Windows.Automation;

internal static partial class Driver
{
    static void ChooseJpegInExportDialog()
    {
        const string jpegName = "JPEG 8 位";
        var dialog = VisibleName("导出 · 当前处理链", ControlType.Window);
        nint window = dialog.Current.NativeWindowHandle;
        if (window == 0 || !Windows().Contains(window))
            throw new InvalidDataException("The export dialog is not owned by the tested process on the private desktop.");
        var combo = dialog.FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox),
            new PropertyCondition(AutomationElement.NameProperty, "快速导出格式")));
        if (combo is null || combo.Current.IsOffscreen || !combo.Current.IsEnabled)
            throw new InvalidDataException("The ordinary export format selector is unavailable.");

        // Use the owning selector, since the popup HWND can expose duplicate wrapper
        // ListItems that have no SelectionItem pattern. The displayed tooltip is bound
        // to the active format and can also confirm it when a peer omits Selection.
        bool IsJpeg() => combo.Current.HelpText.StartsWith("JPEG ·", StringComparison.Ordinal) ||
            combo.TryGetCurrentPattern(SelectionPattern.Pattern, out var selection) &&
            ((SelectionPattern)selection).Current.GetSelection() is [{ Current.Name: jpegName }];
        if (IsJpeg()) return;
        var item = combo.FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
            new PropertyCondition(AutomationElement.NameProperty, jpegName),
            new PropertyCondition(AutomationElement.IsSelectionItemPatternAvailableProperty, true)));
        if (item?.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var selectable) == true)
        {
            ((SelectionItemPattern)selectable).Select();
            if (IsJpeg()) { Log("export dialog selected JPEG by its own item"); return; }
        }

        // Non-editable WPF ComboBox keyboard navigation uses the product's visible
        // format options. Keep the key messages on the isolated export dialog.
        var thread = GetWindowThreadProcessId(window, out var pid);
        if (pid != app.Id || !AttachThreadInput(GetCurrentThreadId(), thread, true))
            throw new InvalidOperationException("Cannot target the isolated export dialog keyboard queue.");
        try
        {
            SetForegroundWindow(window);
            SetFocus(window);
            combo.SetFocus();
            void Key(int key)
            {
                uint flags = (MapVirtualKey((uint)key, 0) << 16) | 1u;
                if (!PostMessage(window, 0x100, key, (nint)flags) ||
                    !PostMessage(window, 0x101, key, unchecked((nint)(int)(flags | 0xC0000000))))
                    throw new InvalidOperationException("Could not post an export selector key.");
            }
            // StudioExportFormatSelector orders Source, JPEG, PNG, TIFF. Collapsed
            // selectors need not expose ListItem peers. Read back the live format.
            Key(0x24); // Home (Source)
            Thread.Sleep(125);
            Key(0x28); // Down (JPEG)
            Until(IsJpeg, "visible JPEG format in the normal export dialog", 5);
            Log("export dialog selected JPEG by focused keyboard navigation");
        }
        finally { AttachThreadInput(GetCurrentThreadId(), thread, false); }
    }

    static void ExportCompositionJpeg(bool customer)
    {
        VisibleName("PhotoStrip", ControlType.List);
        var saved = Doc(work);
        if (!DeliveryDarkMain(saved) || !DeliveryHasConfirmedSelection(saved))
            throw new InvalidDataException("Expected the locked bright version and independent dark main.");
        var targets = saved.GetProperty("targets").EnumerateArray().ToArray();
        int a = Array.FindIndex(targets, t => t.GetProperty("id").GetGuid() == UpperPhoto(saved,"A").GetProperty("id").GetGuid());
        if (targets.Length != 2 || a < 0) throw new InvalidDataException("Missing original RAW pair.");
        DeliveryCheckPhoto(a, true);
        DeliveryCheckPhoto(1-a, false);

        // The format control is shared by ordinary and customer exports. Choosing
        // it in the normal dialog does not require making a throwaway export.
        InvokeVisibleId("PhotoExport", ControlType.Button);
        Click("导出主变体…");
        ChooseJpegInExportDialog();
        Click("取消");
        Until(() => Find(e => Name(e,"导出所选") && !e.Current.IsOffscreen) == null, "close format picker");
        string tag = customer ? "jpeg-confirmed" : "jpeg-a";
        DeliveryExport(tag, customer);
        if (Directory.GetFiles(P(tag),"*.jpg").Length != 1)
            throw new InvalidDataException("Expected one ordinary full-resolution JPEG.");
    }
}
