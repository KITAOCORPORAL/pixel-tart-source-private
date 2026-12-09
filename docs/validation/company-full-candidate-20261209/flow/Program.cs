using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;
using RAWSelectionAssistant.Services.OnlineSelection;

internal static partial class Driver
{
    static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    static AutomationElement[] Cards()
    {
        var strip = Wait(x => Name(x, "PhotoStrip") && !x.Current.IsOffscreen, "photo strip", 30);
        var cards = strip.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem))
            .Cast<AutomationElement>().ToArray();
        if (cards.Length != 2) throw new InvalidDataException("Expected two same-named photos");
        return cards;
    }

    static void CheckPhoto(int index, bool check)
    {
        var box = Cards()[index].FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox));
        var toggle = (TogglePattern)box.GetCurrentPattern(TogglePattern.Pattern);
        var state = check ? ToggleState.On : ToggleState.Off;
        if (toggle.Current.ToggleState != state) toggle.Toggle();
        Until(() => toggle.Current.ToggleState == state, "manual filmstrip selection");
    }

    static void Save(string snapshot, Func<JsonElement, bool> matches)
    {
        var time = File.GetLastWriteTimeUtc(work);
        InvokeVisibleId("PhotoExport", ControlType.Button);
        Click("保存项目 / 重试保存");
        // A previous autosave may finish after the click. Keep exactly the bytes whose
        // contents were checked, even if another save finishes before writing evidence.
        Until(() =>
        {
            if (File.GetLastWriteTimeUtc(work) == time) return false;
            byte[] bytes;
            try { bytes = File.ReadAllBytes(work); }
            catch (IOException) { return false; }
            using var saved = JsonDocument.Parse(bytes);
            if (!matches(saved.RootElement)) return false;
            File.WriteAllBytes(P(snapshot), bytes);
            return true;
        }, "saved document with expected state for " + snapshot);
    }

    static JsonElement Photo(JsonElement doc, string label) => doc.GetProperty("targets").EnumerateArray()
        .Single(t => t.GetProperty("path").GetString() == P(label + "/FRAME.jpg"));

    static bool HasDarkMain(JsonElement doc)
    {
        var b = Photo(doc, "B");
        var main = b.GetProperty("editVersions").EnumerateArray().Single(v => v.GetProperty("isMain").GetBoolean());
        return main.GetProperty("name").GetString() == Alternate && main.GetProperty("mainExplicit").GetBoolean() &&
            main.GetProperty("id").GetGuid() == b.GetProperty("activeEditVersionId").GetGuid() &&
            main.GetProperty("stack").GetProperty("nodes").EnumerateArray().Single().GetProperty("numericParameters").GetProperty("exposure").GetDouble() == -1.5 &&
            b.GetProperty("confirmedCustomerVersion").GetProperty("version").GetProperty("name").GetString() == Approved;
    }

    static bool HasManualA(JsonElement doc) => HasDarkMain(doc) && Photo(doc, "A").GetProperty("selected").GetBoolean() &&
        !Photo(doc, "B").GetProperty("selected").GetBoolean();

    static void Export(string tag, bool customer)
    {
        var directory = P(tag);
        if (Directory.EnumerateFileSystemEntries(directory).Any()) throw new IOException("Output directory must be empty");
        Mark("export " + tag);
        if (customer) VisibleCustomerExport();
        else
        {
            InvokeVisibleId("PhotoExport", ControlType.Button);
            Click("导出主变体…");
            Click("导出所选");
        }
        Folder(directory);
        Until(() => Directory.GetFiles(directory, "*.kitao-export.json").Length == 1, "one completed ordinary export", 45);
        if (!customer)
        {
            Click("取消");
            Until(() => Find(e => Name(e, "导出所选")) == null, "close ordinary export dialog");
        }
    }

    static void PublishAndConfirm()
    {
        Mark("publish selected edits");
        InvokeVisibleId("PhotoSendOnlineSelection", ControlType.Button);
        Click("OnlineUploadProxies");
        Wait(e => e.Current.Name.Contains("服务确认 2 张"), "both proxies uploaded");
        Click("OnlinePublish");
        Wait(e => Name(e, "OnlineCopyLink"), "issued customer invitation");
        // Read only the invitation for this new album from its own provider. The clipboard
        // belongs to the interactive window station and is shared with the photographer.
        var online = P("runtime/OnlineSelection");
        using var workspace = JsonDocument.Parse(File.ReadAllText(Path.Combine(online, "workspace.json")));
        var id = workspace.RootElement.GetProperty("Projects").EnumerateArray().Single().GetProperty("Id").GetGuid();
        var endpoint = new Uri(Environment.GetEnvironmentVariable("PIXELTART_SELECTION_ENDPOINT")!);
        using var provider = new HttpOnlineSelectionProvider(endpoint, Path.Combine(online, "http-owner-access.bin"), string.Empty);
        var link = new Uri(provider.PublishedLink(id) ?? throw new InvalidDataException("Fresh product link is missing"));
        if (!link.IsLoopback || link.GetLeftPart(UriPartial.Authority) != endpoint.GetLeftPart(UriPartial.Authority))
            throw new InvalidDataException("Expected this run's invitation");
        File.WriteAllText(P("private/invitation.tmp"), link.AbsoluteUri);
        File.Move(P("private/invitation.tmp"), P("private/invitation"));
        Until(() => File.Exists(P("browser.json")), "customer confirmation in a fresh Chrome context", 95);
        Mark("sync confirmation");
        Click("OnlineRefreshResults");
        Click("交付结果");
        Click("OnlineSyncWorkflow");
        Folder(P("archive"));
        Until(() => {
            using var saved = JsonDocument.Parse(File.ReadAllBytes(work));
            return saved.RootElement.TryGetProperty("confirmedCustomerAlbumId", out var album) && album.GetGuid() == id;
        }, "same album written to original project");
        Click("PrimaryNavigationReferenceColor");
        Wait(e => Name(e, "PhotoSendOnlineSelection") && !e.Current.IsOffscreen, "default darkroom after sync");
        Save("after-confirm.json", doc => doc.GetProperty("confirmedCustomerAlbumId").GetGuid() == id &&
            !Photo(doc, "A").GetProperty("selected").GetBoolean() && Photo(doc, "B").GetProperty("selected").GetBoolean());
    }

    static void ShowVariants()
    {
        Click("文件与编辑操作");
        Click("变体与历史");
        Wait(e => Name(e, "HistoryVersions") && !e.Current.IsOffscreen, "variant list");
    }

    static void SelectAlternateMain()
    {
        Mark("photographer changes the main variant");
        var list = Wait(e => Name(e, "HistoryVersions"), "variant list");
        var alternate = list.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem))
            .Cast<AutomationElement>().Single(row => row.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, Alternate)) != null);
        ((SelectionItemPattern)alternate.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
        Until(() => Elements().Any(e => !e.Current.IsOffscreen && e.Current.Name.Contains("· " + Alternate + " ·")), "active dark variant");
        var button = Wait(e => Name(e, "设主变体") && !e.Current.IsOffscreen && e.TryGetCurrentPattern(InvokePattern.Pattern, out _), "set as main");
        ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        Save("after-main-change.json", HasDarkMain);
    }

    static void ReadConfirmation(string phaseName, bool baseline)
    {
        static bool Marked(AutomationElement card) => card.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.AutomationIdProperty, "PhotoCustomerConfirmedBadge"))
            .Cast<AutomationElement>().Any(e => !e.Current.IsOffscreen && e.Current.Name == "客户已确认");
        var cards = Cards();
        var badgeOnA = Marked(cards[0]);
        var badgeOnB = Marked(cards[1]);
        var display = baseline ? Find(e => Name(e, "PhotoCustomerConfirmedDetails")) :
            Wait(e => Name(e, "PhotoCustomerConfirmedDetails") && !e.Current.IsOffscreen, "visible frozen photo details");
        var detail = display?.Current.Name ?? "";
        Write(phaseName + "-ui.json", new { badgeOnA, badgeOnB, detail });
        if (baseline)
        {
            if (badgeOnB || detail.Length != 0) throw new InvalidDataException("Old build already shows the receipt");
        }
        else if (badgeOnA || !badgeOnB || !detail.Contains(P("B/FRAME.jpg")) || !detail.Contains(Approved) || !detail.Contains("1.25 EV"))
            throw new InvalidDataException("Frozen edit is not identifiable on screen");
    }

    static void Pass(Guid projectId, bool first, bool baseline)
    {
        var name = first ? "first" : "reopen";
        Mark(name + " launch");
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(executable)! };
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("PIXEL_TART_") || k.StartsWith("KITAO_")).ToArray()) start.Environment.Remove(key);
        start.Environment["PIXEL_TART_ISOLATED_RUNTIME"] = "1";
        start.Environment["PIXEL_TART_ISOLATED_RUNTIME_ROOT"] = P("runtime");
        start.Environment["LOCALAPPDATA"] = P("runtime-local");
        start.Environment["TEMP"] = start.Environment["TMP"] = P("runtime-temp");
        start.ArgumentList.Add("--workflow-project=" + projectId);
        start.ArgumentList.Add("--studio-resume=" + work);
        if (first)
        {
            start.Environment["DOTNET_STARTUP_HOOKS"] = Environment.GetEnvironmentVariable("FLOW_OBSERVER");
            start.Environment["KITAO_SPLIT_OBSERVATION"] = root;
        }
        app = Process.Start(start)!;
        var target = app;
        var guard = new Thread(() => Guard(name, target));
        guard.Start();
        try
        {
            Write(name + "-launch.json", new { app.Id, projectId, version = FileVersionInfo.GetVersionInfo(executable).ProductVersion,
                exeSha256 = Hash(executable), dllSha256 = Hash(Path.ChangeExtension(executable, ".dll")), coreSha256 = Hash(Path.Combine(start.WorkingDirectory, "RAWSelectionAssistant.Core.dll")) });
            Wait(e => Name(e, "PhotoSendOnlineSelection") && !e.Current.IsOffscreen, "ordinary project window", 40);
            if (first)
            {
                Mark("set B exposure through visible photo editor");
                var slider = Wait(e => Name(e,"CompactStudioSlider-BasicTone-exposure") && e.Current.IsEnabled,
                    "ordinary basic exposure slider");
                if (slider.Current.IsOffscreen) slider.SetFocus();
                Until(() => !slider.Current.IsOffscreen,"exposure slider in view");
                var exposure = (RangeValuePattern)slider.GetCurrentPattern(RangeValuePattern.Pattern);
                if (exposure.Current.Value != 0) throw new InvalidDataException("B must start neutral");
                exposure.SetValue(1.25);
                Until(() => exposure.Current.Value == 1.25, "brightness changed in visible slider");
                Save("before-publication.json", doc => Photo(doc,"B").GetProperty("editVersions").EnumerateArray().Any(v => v.GetProperty("name").GetString()==Approved && v.GetProperty("stack").GetProperty("nodes")[0].GetProperty("numericParameters").GetProperty("exposure").GetDouble()==1.25));
                CheckPhoto(0, false);
                Export("approved-control", false);
                CheckPhoto(0, true);
                var seam = new ProcessStartInfo(Environment.GetEnvironmentVariable("FLOW_SEAM_DRIVER")!) { UseShellExecute=false };
                seam.ArgumentList.Add(root); seam.ArgumentList.Add(app.Id.ToString()); seam.ArgumentList.Add(executable);
                using (var probe = Process.Start(seam)!)
                {
                    if (!probe.WaitForExit(90000) || probe.ExitCode != 0) throw new InvalidDataException("same-window split verification failed");
                }
                PublishAndConfirm();
                ShowVariants();
                SelectAlternateMain();
                Export("current-control", false);
                CheckPhoto(0, true);
                CheckPhoto(1, false);
                Save("manual-selection.json", HasManualA);
            }
            else Save("after-reopen.json", HasManualA);
            ShowVariants();
            ReadConfirmation(name, baseline);
            Export(first ? "first" : "second", true);
            Mark(name + " normal exit");
            Click("关闭窗口");
            if (!app.WaitForExit(22000) || app.ExitCode != 0) throw new IOException("Ordinary window did not close normally");
        }
        catch
        {
            if (!app.HasExited)
                Write(name + "-failure-ui.json", Elements().Select(e => new { id = e.Current.AutomationId, hidden = e.Current.IsOffscreen,
                    label = e.Current.Name.Contains("http", StringComparison.OrdinalIgnoreCase) || e.Current.Name.Length > 120 ? "[omitted]" : e.Current.Name }).ToArray());
            throw;
        }
        finally
        {
            if (!app.HasExited) { app.CloseMainWindow(); if (!app.WaitForExit(4000)) lock (ProcessLock) if (!app.HasExited) app.Kill(); }
            guard.Join();
            app.Dispose();
        }
    }

    [STAThread] static int Main(string[] args)
    {
        if (args.Length != 3 || args[2] is not ("candidate" or "baseline")) return 2;
        root = Path.GetFullPath(args[0]); executable = Path.GetFullPath(args[1]); work = P("project.ptstudio.json");
        desktop = GetThreadDesktop(GetCurrentThreadId());
        var input = OpenInputDesktop(0, false, 1);
        var inputName = DesktopName(input);
        if (input != 0) CloseDesktop(input);
        var current = DesktopName(desktop);
        if (current != Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP") || !current.StartsWith("KitaoQA_") || current == inputName) return 4;
        try
        {
            if (File.Exists(work)) throw new IOException("Run already has a project");
            var owner = Environment.GetEnvironmentVariable("PIXELTART_SELECTION_OWNER_KEY")!;
            File.WriteAllBytes(P("private/service-owner.dpapi"), ProtectedData.Protect(System.Text.Encoding.UTF8.GetBytes(owner), null, DataProtectionScope.CurrentUser));
            var endpoint = new Uri(Environment.GetEnvironmentVariable("PIXELTART_SELECTION_ENDPOINT")!);
            Write("private/service-profile.json", new {schemaVersion=1,port=endpoint.Port,instanceId=File.ReadAllText(P("service-state/service-instance.id")).Trim()});
            var id = Seed();
            Pass(id, true, args[2] == "baseline");
            Pass(id, false, args[2] == "baseline");
            return 0;
        }
        catch (Exception e) { Log(e.ToString()); return 1; }
    }
}
