using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Automation;

// Lower-half delivery replay. The launcher owns the process and isolated service.
// This file intentionally uses only WindowDriver shared state and UI helpers.
internal static partial class Driver
{
    public static void RunDelivery(bool reopen)
    {
        var pass = reopen ? "reopen" : "first";
        Mark("delivery lower half " + pass);
        DeliveryWaitDarkroom();
        DeliveryShowVariants();
        DeliveryWriteUi(pass + "-before.json");

        if (!reopen)
        {
            DeliveryPublishAndWaitForCustomer();
            DeliveryWaitForConfirmation();
            DeliveryCreateDarkMain();
            DeliveryExport("current-main", customer: false);
            DeliverySave("after-main-change.json", DeliveryHasConfirmedSelection);
            DeliveryWriteUi("first-after.json");
        }
        else
        {
            DeliverySave("reopen-state.json", DeliveryHasConfirmedSelection);
            DeliveryExport("reopen-main", customer: false);
            DeliveryWriteUi("reopen-after.json");
        }

        DeliveryExport(reopen ? "second" : "first", customer: true);
    }

    static void DeliveryWaitDarkroom() => Wait(e => Name(e, "PhotoSendOnlineSelection") && !e.Current.IsOffscreen, "darkroom delivery controls", 45);

    static AutomationElement[] DeliveryCards()
    {
        var strip = Wait(e => Name(e, "PhotoStrip") && !e.Current.IsOffscreen, "photo strip", 30);
        var cards = strip.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem)).Cast<AutomationElement>().ToArray();
        if (cards.Length != 2) throw new InvalidDataException("Expected exactly two ARW cards");
        return cards;
    }

    static void DeliveryCheckPhoto(int index, bool check)
    {
        var box = DeliveryCards()[index].FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox));
        if (box is null) throw new InvalidDataException("Photo card has no selection checkbox");
        var toggle = (TogglePattern)box.GetCurrentPattern(TogglePattern.Pattern);
        var state = check ? ToggleState.On : ToggleState.Off;
        if (toggle.Current.ToggleState != state) toggle.Toggle();
        Until(() => toggle.Current.ToggleState == state, "photo selection state");
    }

    static void DeliveryPublishAndWaitForCustomer()
    {
        Mark("publish selected ARW edits");
        InvokeVisibleId("PhotoSendOnlineSelection", ControlType.Button);
        Click("OnlineUploadProxies");
        Wait(e => e.Current.Name.Contains("服务确认 2 张"), "two ARW previews uploaded", 60);
        Click("OnlinePublish");
        Wait(e => Name(e, "OnlineCopyLink"), "customer invitation", 45);
        var invitation = P("private/invitation");
        Until(() => File.Exists(invitation), "invitation handoff", 45);
    }

    static void DeliveryWaitForConfirmation()
    {
        Until(() => File.Exists(P("browser.json")), "customer confirmation", 120);
        Mark("sync customer confirmation");
        Click("OnlineRefreshResults");
        Click("交付结果");
        Click("OnlineSyncWorkflow");
        Until(() => File.Exists(work) && DeliveryDocumentHasAlbum(), "confirmation written to work file", 50);
        Click("PrimaryNavigationReferenceColor");
        DeliveryWaitDarkroom();
    }

    static bool DeliveryDocumentHasAlbum()
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(work));
            return doc.RootElement.TryGetProperty("confirmedCustomerAlbumId", out var album) && album.ValueKind == JsonValueKind.String && album.GetGuid() != Guid.Empty;
        }
        catch (Exception) { return false; }
    }

    static void DeliverySelectAlternateMain()
    {
        Mark("photographer changes main ARW variant");
        DeliveryShowVariants();
        var list = Wait(e => Name(e, "HistoryVersions") && !e.Current.IsOffscreen, "variant list", 30);
        var rows = list.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem)).Cast<AutomationElement>().ToArray();
        if (rows.Length < 2) throw new InvalidDataException("No alternate version available after confirmation");
        var current = rows.FirstOrDefault(r => r.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "客户已确认")) != null);
        var alternate = rows.FirstOrDefault(r => !ReferenceEquals(r, current) && r.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "客户已确认")) == null) ?? rows[^1];
        if (alternate.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var pattern)) ((SelectionItemPattern)pattern).Select();
        var setMain = Wait(e => Name(e, "设主变体") && !e.Current.IsOffscreen && e.TryGetCurrentPattern(InvokePattern.Pattern, out _), "set main variant", 30);
        ((InvokePattern)setMain.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        Until(() => Elements().Any(e => !e.Current.IsOffscreen && e.Current.Name.Contains("·") && e.Current.Name.Contains("主")), "alternate main active", 30);
    }

    static void DeliveryCreateDarkMain()
    {
        Mark("create photographer dark main from confirmed bright variant");
        DeliveryShowVariants();
        Click("复制当前 F3");
        Until(() => Find(e => Name(e, "CompactStudioSlider-BasicTone-exposure") && !e.Current.IsOffscreen) != null,
            "copied variant exposure control", 30);
        var slider = Wait(e => Name(e, "CompactStudioSlider-BasicTone-exposure") && !e.Current.IsOffscreen && e.TryGetCurrentPattern(RangeValuePattern.Pattern, out _), "exposure slider", 30);
        var range = (RangeValuePattern)slider.GetCurrentPattern(RangeValuePattern.Pattern);
        range.SetValue(-1.5);
        Until(() => Math.Abs(range.Current.Value + 1.5) < .001, "dark exposure", 30);
        var nameBox = Find(e => e.Current.ControlType == ControlType.Edit && !e.Current.IsOffscreen && e.TryGetCurrentPattern(ValuePattern.Pattern, out _));
        if (nameBox is not null)
        {
            var value = (ValuePattern)nameBox.GetCurrentPattern(ValuePattern.Pattern);
            value.SetValue("摄影师暗版");
            Click("重命名");
        }
        Click("设主变体");
        DeliverySave("after-main-change.json", DeliveryHasConfirmedSelection);
    }

    static void DeliveryShowVariants()
    {
        Click("文件与编辑操作");
        Click("变体与历史");
        Wait(e => Name(e, "HistoryVersions") && !e.Current.IsOffscreen, "variant history", 30);
    }

    static void DeliveryExport(string tag, bool customer)
    {
        var directory = P(tag);
        Directory.CreateDirectory(directory);
        if (Directory.EnumerateFileSystemEntries(directory).Any()) throw new IOException("Output directory must be empty: " + directory);
        Mark("export " + tag);
        InvokeVisibleId("PhotoExport", ControlType.Button);
        if (customer) InvokeVisibleId("PhotoExportCustomerSelection", ControlType.MenuItem);
        else Click("导出主变体…");
        if (!customer) Click("导出所选");
        Folder(directory);
        Until(() => Directory.GetFiles(directory, "*.kitao-export.json").Length == 1, "completed export " + tag, 90);
        Write(tag + "-files.json", Directory.GetFiles(directory).Select(Path.GetFileName).ToArray());
        var receipt = Directory.GetFiles(directory, "*.kitao-export.json").Single();
        using var receiptDoc = JsonDocument.Parse(File.ReadAllBytes(receipt));
        Write(tag + "-receipt.json", receiptDoc.RootElement.Clone());
        if (!customer) { Click("取消"); Until(() => Find(e => Name(e, "导出所选")) == null, "close export dialog", 15); }
    }

    static void DeliverySave(string snapshot, Func<JsonElement, bool> matches)
    {
        var before = File.GetLastWriteTimeUtc(work);
        InvokeVisibleId("PhotoExport", ControlType.Button);
        Click("保存项目 / 重试保存");
        Until(() =>
        {
            if (File.GetLastWriteTimeUtc(work) == before) return false;
            try
            {
                var bytes = File.ReadAllBytes(work);
                using var doc = JsonDocument.Parse(bytes);
                if (!matches(doc.RootElement)) return false;
                File.WriteAllBytes(P(snapshot), bytes);
                return true;
            }
            catch (IOException) { return false; }
            catch (JsonException) { return false; }
        }, "saved delivery state " + snapshot, 40);
    }

    static bool DeliveryHasConfirmedSelection(JsonElement doc)
    {
        if (!doc.TryGetProperty("confirmedCustomerAlbumId", out _)) return false;
        if (!doc.TryGetProperty("targets", out var targets)) return false;
        return targets.EnumerateArray().Count(t => t.TryGetProperty("confirmedCustomerVersion", out _)) == 1;
    }

    static void DeliveryWriteUi(string name)
    {
        var cards = DeliveryCards();
        Write(name, new
        {
            cards = cards.Select(c => new
            {
                name = c.Current.Name,
                automationId = c.Current.AutomationId,
                confirmed = c.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "PhotoCustomerConfirmedBadge"))
                    .Cast<AutomationElement>().Any(e => !e.Current.IsOffscreen && e.Current.Name == "客户已确认")
            }).ToArray(),
            detail = Find(e => Name(e, "PhotoCustomerConfirmedDetails") && !e.Current.IsOffscreen)?.Current.Name ?? ""
        });
    }
}
