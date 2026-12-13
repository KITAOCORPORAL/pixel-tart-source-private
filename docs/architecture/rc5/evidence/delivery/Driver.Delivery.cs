using System;
using System.IO;
using System.Linq;
using RAWSelectionAssistant.Services.OnlineSelection;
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
        var targetB = P("sources/B/FRAME.ARW");
        bool IsB(JsonElement t) => string.Equals(Path.GetFullPath(t.GetProperty("path").GetString()!),targetB,StringComparison.OrdinalIgnoreCase);
        var snapshot = reopen ? "reopen-state.json" : "before-publication.json";
        DeliverySave(snapshot, doc => {
            var target = doc.GetProperty("targets").EnumerateArray().Single(IsB);
            return doc.GetProperty("activeTargetId").GetGuid()==target.GetProperty("id").GetGuid() && (reopen ? DeliveryDarkMain(doc) : target.GetProperty("editVersions").EnumerateArray().Any(v => v.GetProperty("id").GetGuid()==target.GetProperty("activeEditVersionId").GetGuid() && DeliveryExposure(v)==1.25));
        });
        using var saved = JsonDocument.Parse(File.ReadAllBytes(P(snapshot)));
        var order = saved.RootElement.GetProperty("targets").EnumerateArray().ToArray();
        var b = Array.FindIndex(order, IsB); var a = 1-b;
        if (order.Length!=2 || b<0) throw new InvalidDataException("Unexpected RAW target set");

        if (!reopen)
        {
            DeliveryCheckPhoto(a, false); DeliveryCheckPhoto(b, true);
            DeliveryExport("approved-control", false);
            DeliveryCheckPhoto(a, true);
            DeliverySave("before-send.json", doc => doc.GetProperty("targets").EnumerateArray().All(t => t.GetProperty("selected").GetBoolean()));
            DeliveryPublishAndWaitForCustomer();
            DeliveryWaitForConfirmation();
            OpenUpperPhoto(UpperCard("B"));
            DeliverySave("after-confirm.json", doc => DeliveryHasConfirmedSelection(doc) &&
                doc.GetProperty("activeTargetId").GetGuid()==UpperPhoto(doc,"B").GetProperty("id").GetGuid());
            DeliveryCreateDarkMain();
            DeliveryExport("current-main", customer: false);
            DeliveryWriteUi("first-after.json");
        }
        else
        {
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
        // Both full-resolution RAW edits must finish preparing before the album page opens.
        Wait(e => Name(e, "OnlineUploadProxies") && !e.Current.IsOffscreen && e.Current.IsEnabled,
            "prepared RAW previews ready to upload", 120);
        Click("OnlineUploadProxies");
        Wait(e => e.Current.Name.Contains("服务确认 2 张"), "two ARW previews uploaded", 60);
        Click("OnlinePublish");
        Wait(e => Name(e, "OnlineCopyLink"), "customer invitation", 45);
        WriteCustomerInvitation();
    }

    static void WriteCustomerInvitation()
    {
        var online=P("runtime/OnlineSelection");
        using var state=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(online,"workspace.json")));
        var album=state.RootElement.GetProperty("Projects").EnumerateArray().Single().GetProperty("Id").GetGuid();
        var endpoint=new Uri(Environment.GetEnvironmentVariable("PIXELTART_SELECTION_ENDPOINT")!);
        using var provider=new HttpOnlineSelectionProvider(endpoint,Path.Combine(online,"http-owner-access.bin"),string.Empty);
        var link=new Uri(provider.PublishedLink(album)??throw new InvalidDataException("Isolated album invitation missing"));
        if (!link.IsLoopback || link.GetLeftPart(UriPartial.Authority)!=endpoint.GetLeftPart(UriPartial.Authority)) throw new InvalidDataException("Wrong service origin");
        File.WriteAllText(P("private/invitation.tmp"),link.AbsoluteUri);
        File.Move(P("private/invitation.tmp"),P("private/invitation"));
    }

    static void DeliveryWaitForConfirmation()
    {
        Until(() => File.Exists(P("browser.json")) || File.Exists(P("client-error.txt")), "customer confirmation", 120);
        if (!File.Exists(P("browser.json"))) throw new IOException("HTTP confirmation failed");
        Mark("sync customer confirmation");
        Click("OnlineRefreshResults");
        Click("交付结果");
        Click("OnlineSyncWorkflow");
        Directory.CreateDirectory(P("archive")); Folder(P("archive"));
        Until(() => File.Exists(work) && DeliveryDocumentHasAlbum(), "confirmation written to work file", 50);
        Click("PrimaryNavigationOnlineSelection");
        Click("交付结果");
        Rc5LocateAndCopyRaw("first");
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

    static void DeliveryCreateDarkMain()
    {
        Mark("create photographer dark main from confirmed bright variant");
        DeliveryShowVariants();
        var photo=UpperPhoto(Doc(work),"B");
        var current=ActiveVersion(photo);
        var frozen=photo.GetProperty("confirmedCustomerVersion").GetProperty("version").GetProperty("id").GetGuid();
        if(current.GetProperty("id").GetGuid()==frozen) Click("复制当前 F3");
        else if(!current.TryGetProperty("originVersionId",out var origin) || origin.ValueKind!=JsonValueKind.String || origin.GetGuid()!=frozen || DeliveryExposure(current)!=1.25)
            throw new InvalidDataException("The active edit is neither the confirmed bright edit nor its user-created duplicate");
        Wait(e=>!e.Current.IsOffscreen && e.Current.Name.Contains("· 副本 "), "active independent copy",45);
        var rename=Wait(e => e.Current.ControlType==ControlType.Edit && e.Current.HelpText.Contains("当前变体新名称") && e.TryGetCurrentPattern(ValuePattern.Pattern,out _),"variant name input");
        if(rename.Current.IsOffscreen) rename.SetFocus();
        ((ValuePattern)rename.GetCurrentPattern(ValuePattern.Pattern)).SetValue("摄影师暗版");
        Click("重命名");
        Wait(e=>!e.Current.IsOffscreen && e.Current.Name.Contains("· 摄影师暗版 ·"),"renamed copy");
        Click("设主变体");
        Click("文件与编辑操作"); Click("所有现有调整工具");
        var slider=Wait(e=>Name(e,"CompactStudioSlider-BasicTone-exposure") && e.TryGetCurrentPattern(RangeValuePattern.Pattern,out _),"dark exposure control");
        if(slider.Current.IsOffscreen) slider.SetFocus();
        Until(()=>!slider.Current.IsOffscreen,"visible exposure control");
        var range=(RangeValuePattern)slider.GetCurrentPattern(RangeValuePattern.Pattern);
        if(Math.Abs(range.Current.Value-1.25)>.001) throw new InvalidDataException("Duplicate did not retain approved exposure");
        range.SetValue(-1.5);
        DeliverySave("after-main-change.json", DeliveryDarkMain);
        DeliveryShowVariants();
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
        return targets.EnumerateArray().Count(t => t.TryGetProperty("confirmedCustomerVersion", out var binding) && binding.ValueKind==JsonValueKind.Object) == 1;
    }

    static double DeliveryExposure(JsonElement version)
    {
        if (!version.TryGetProperty("stack", out var stack) || stack.ValueKind != JsonValueKind.Object) return 0;
        var nodes=stack.GetProperty("nodes").EnumerateArray().Where(n=>n.GetProperty("enabled").GetBoolean() && n.GetProperty("type").GetInt32()==7);
        return nodes.SingleOrDefault() is var n && n.ValueKind==JsonValueKind.Object && n.GetProperty("numericParameters").TryGetProperty("exposure",out var ev) ? ev.GetDouble() : 0;
    }
    static bool DeliveryDarkMain(JsonElement doc)
    {
        if(!DeliveryHasConfirmedSelection(doc)) return false;
        var b=doc.GetProperty("targets").EnumerateArray().Single(t=>string.Equals(t.GetProperty("path").GetString(),P("sources/B/FRAME.ARW"),StringComparison.OrdinalIgnoreCase));
        var main=b.GetProperty("editVersions").EnumerateArray().SingleOrDefault(v=>v.GetProperty("isMain").GetBoolean());
        return main.ValueKind==JsonValueKind.Object && main.GetProperty("mainExplicit").GetBoolean() && main.GetProperty("id").GetGuid()==b.GetProperty("activeEditVersionId").GetGuid() && DeliveryExposure(main)==-1.50 && DeliveryExposure(b.GetProperty("confirmedCustomerVersion").GetProperty("version"))==1.25;
    }
    static void DeliveryWriteUi(string name)
    {
        var cards = DeliveryCards();
        using var snapshot=JsonDocument.Parse(File.ReadAllBytes(work));
        var targets=snapshot.RootElement.GetProperty("targets").EnumerateArray().ToArray();
        var screenshotTag=Path.GetFileNameWithoutExtension(name);
        File.WriteAllText(P("capture.txt"),screenshotTag);
        Until(()=>File.Exists(P(screenshotTag+".png")),"rendered customer confirmation screenshot",10);
        Write(name, new
        {
            cards = cards.Select((c,i) => new
            {
                name = c.Current.Name,
                path = targets[i].GetProperty("path").GetString(),
                targetId = targets[i].GetProperty("id").GetGuid(),
                automationId = c.Current.AutomationId,
                confirmed = c.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "PhotoCustomerConfirmedBadge"))
                    .Cast<AutomationElement>().Any(e => !e.Current.IsOffscreen && e.Current.Name == "客户已确认")
            }).ToArray(),
            detail = Find(e => Name(e, "PhotoCustomerConfirmedDetails") && !e.Current.IsOffscreen)?.Current.Name ?? ""
        });
    }
}
