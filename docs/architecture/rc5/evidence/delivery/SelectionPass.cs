using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Automation;

internal static partial class Driver
{
    static string SourcePath(string role) => Directory.GetFiles(P("sources/" + role), "FRAME.*").Single(path =>
        Path.GetExtension(path).ToLowerInvariant() is ".arw" or ".cr3");

    static int SelectionPass(bool delivery)
    {
        if (File.Exists(P("blocked-raw.json"))) throw new InvalidDataException("RAW import refused");
        if (!RunPass("grade", true, () =>
        {
            EditReopened();
            DeliveryWaitDarkroom();
            DeliveryShowVariants();
            var initial = Doc(work);
            var b = UpperPhoto(initial, "B");
            if (DeliveryExposure(ActiveVersion(b)) != 1.25) throw new InvalidDataException("B not bright before sending");
            // Use identical normal UI setup and warm-up for both timing and delivery.
            SelectOnly("B");
            DeliveryExport("approved-control", false);
            SelectOnly(null);
            DeliverySave("before-send.json", doc => doc.GetProperty("targets").EnumerateArray().All(t => t.GetProperty("selected").GetBoolean())
                && doc.GetProperty("activeTargetId").GetGuid() == b.GetProperty("id").GetGuid());
            TimedPublication();
            if (!delivery)
            {
                Until(() => File.Exists(P("customer-inspection.json")) || File.Exists(P("client-error.txt")), "HTTP preview readback", 80);
                if (!File.Exists(P("customer-inspection.json"))) throw new IOException("HTTP readback failed");
                return;
            }
            DeliveryWaitForConfirmation();
            OpenUpperPhoto(UpperCard("B"));
            DeliverySave("after-confirm.json", doc => DeliveryHasConfirmedSelection(doc) &&
                doc.GetProperty("activeTargetId").GetGuid() == b.GetProperty("id").GetGuid());
            SelectOnly("B");
            DeliveryCreateDarkMain();
            SelectOnly("B");
            DeliveryExport("current-main", false);
            SelectOnly("A");
            DeliverySave("manual-before.json", ManualA);
            DeliveryWriteUi("first-after.json");
            DeliveryExport("first", true);
        })) return 1;
        if (!delivery) return 0;
        return RunPass("reopen", true, () =>
        {
            DeliveryWaitDarkroom();
            DeliveryShowVariants();
            CheckRestoredSelection();
            DeliverySave("reopen-state.json", ManualA);
            DeliveryWriteUi("reopen-after.json");
            Rc5ReopenCopy();
            // The first two exports must use the untouched, reopened checkboxes.
            DeliveryExport("second", true);
            CheckRestoredSelection();
            DeliveryExport("a-control", false);
            // The normal main-version dialog exports checked cards. Explicitly switch
            // to B only for this control and put A back before leaving the project.
            SelectOnly("B");
            DeliverySave("reopen-b-only.json", d => DeliveryDarkMain(d) && !Checked(d, "A") && Checked(d, "B"));
            DeliveryExport("reopen-main", false);
            SelectOnly("A");
            DeliverySave("manual-final.json", ManualA);
            CheckRestoredSelection();
        }) ? 0 : 1;
    }

    static AutomationElement SelectionControl(string id, Func<AutomationElement,bool>? condition = null)
    {
        var query = new PropertyCondition(AutomationElement.AutomationIdProperty, id);
        var timer = Stopwatch.StartNew();
        do
        {
            if (app.HasExited) throw new InvalidOperationException("Product exited during " + id);
            foreach (var h in Windows())
            {
                try
                {
                    var match = AutomationElement.FromHandle(h).FindFirst(TreeScope.Descendants, query);
                    if (match != null && match.Current.ProcessId == app.Id && !match.Current.IsOffscreen &&
                        match.Current.IsEnabled && match.Current.BoundingRectangle.Width > 0 && match.Current.BoundingRectangle.Height > 0 &&
                        (condition?.Invoke(match) ?? true))
                        return match;
                }
                catch (ElementNotAvailableException) { }
            }
            Thread.Sleep(20);
        } while (timer.Elapsed.TotalSeconds < 120);
        throw new TimeoutException("No enabled visible " + id);
    }

    static void TimedPublication()
    {
        void Invoke(string id)
        {
            var action = (InvokePattern)SelectionControl(id).GetCurrentPattern(InvokePattern.Pattern);
            Mark("invoke visible " + id);
            action.Invoke();
        }
        Invoke("PhotoSendOnlineSelection");
        Invoke("OnlineUploadProxies");
        SelectionControl("OnlineUploadSummary", x => x.Current.Name.Contains("服务确认 2 张"));
        Invoke("OnlinePublish");
        SelectionControl("OnlineCopyLink");
        WriteCustomerInvitation();
    }

    static bool Checked(JsonElement doc, string role) => UpperPhoto(doc, role).GetProperty("selected").GetBoolean();
    static bool ManualA(JsonElement doc) => DeliveryDarkMain(doc) && Checked(doc, "A") && !Checked(doc, "B") &&
        doc.GetProperty("activeTargetId").GetGuid() == UpperPhoto(doc, "B").GetProperty("id").GetGuid();

    static void CheckRestoredSelection()
    {
        foreach (var role in new[] {"A", "B"})
        {
            var box = UpperCard(role).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox));
            var state = ((TogglePattern)box.GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState;
            if (box.Current.IsOffscreen || state != (role == "A" ? ToggleState.On : ToggleState.Off))
                throw new InvalidDataException("Reopened checkbox mismatch: " + role);
            Log($"visible checkbox {role} {state}");
        }
    }

    static void SelectOnly(string? role)
    {
        var targets = Doc(work).GetProperty("targets").EnumerateArray().ToArray();
        foreach (var label in new[] {"A", "B"}.OrderByDescending(label => label == role))
        {
            int index = Array.FindIndex(targets, t => string.Equals(t.GetProperty("path").GetString(), SourcePath(label), StringComparison.OrdinalIgnoreCase));
            if (index < 0 || targets.Length != 2) throw new InvalidDataException("Unknown card " + label);
            DeliveryCheckPhoto(index, role is null || role == label);
        }
    }
}
