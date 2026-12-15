using System.IO;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.Core.Services.OnlineSelection;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Services.OnlineSelection;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class Rc8SelectionHttpWorkflowTests
{
    [TestMethod]
    public Task DesktopAndRealHttpPersistNotesTwentySelectionsNotificationsAndNewConfirmation() => RunSta(async () =>
    {
        var root = Path.Combine(Path.GetTempPath(), "RC8-selection-http-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var program = Environment.GetEnvironmentVariable("KITAO_RC8_SELECTION_SERVER");
        if (string.IsNullOrWhiteSpace(program))
        {
            var bin = new DirectoryInfo(AppContext.BaseDirectory).Parent?.Parent;
            var candidates = bin is null || !Directory.Exists(Path.Combine(bin.FullName, "PixelTart.SelectionApi.Server")) ? [] : Directory.GetFiles(Path.Combine(bin.FullName, "PixelTart.SelectionApi.Server"), "PixelTart.SelectionApi.Server.exe", SearchOption.AllDirectories);
            program = candidates.Length == 1 ? candidates[0] : null;
        }
        if (string.IsNullOrWhiteSpace(program) || !File.Exists(program)) Assert.Inconclusive("Build the formal SelectionApi.Server in this artifacts tree or configure KITAO_RC8_SELECTION_SERVER.");
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
        var endpoint = new Uri("http://127.0.0.1:" + port);
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var start = new ProcessStartInfo(program!) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment["PIXELTART_SELECTION_LOCALDEV_ROOT"] = Path.Combine(root, "service");
        start.Environment["PIXELTART_SELECTION_LOCALDEV_PORT"] = port.ToString(); start.Environment["PIXELTART_SELECTION_OWNER_KEY"] = key;
        using var service = Process.Start(start)!; _ = service.StandardOutput.ReadToEndAsync(); _ = service.StandardError.ReadToEndAsync();
        try
        {
            using var http = new HttpClient { BaseAddress = endpoint };
            var ready = false;
            for (var i = 0; i < 100; i++) { try { ready = (await http.GetAsync("/health/ready")).IsSuccessStatusCode; } catch (HttpRequestException) { } if (ready) break; await Task.Delay(50); }
            Assert.IsTrue(ready, "Isolated HTTP service ready");
            var configured = Environment.GetEnvironmentVariable("KITAO_RC8_SELECTION_INPUT");
            string[] paths; Guid workflow;
            if (!string.IsNullOrWhiteSpace(configured))
            {
                var input = JsonDocument.Parse(await File.ReadAllTextAsync(configured));
                workflow = input.RootElement.GetProperty("projectId").GetGuid();
                paths = input.RootElement.GetProperty("paths").EnumerateArray().Select(p => p.GetString()!).ToArray();
                Assert.IsTrue(paths.Length >= 100 && paths.All(File.Exists) && paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() == paths.Length, "Explicit isolated source list");
            }
            else
            {
                workflow = Guid.NewGuid(); paths = new string[100];
                for (var i = 0; i < paths.Length; i++)
                {
                    var folder = Path.Combine(root, "generated", i.ToString()); Directory.CreateDirectory(folder);
                    paths[i] = Path.Combine(folder, "SAME.jpg");
                    var pixels = Enumerable.Range(0, 64 * 48 * 3).Select(x => (byte)((x + i * 7) % 251)).ToArray();
                    var image = BitmapSource.Create(64, 48, 96, 96, PixelFormats.Rgb24, null, pixels, 64 * 3);
                    var encoder = new JpegBitmapEncoder { QualityLevel = 90 }; encoder.Frames.Add(BitmapFrame.Create(image));
                    using var file = File.Create(paths[i]); encoder.Save(file);
                }
            }
            var hashes = paths.ToDictionary(p => p, p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))));
            var store = new JsonSelectionWorkspaceStore(Path.Combine(root, "workspace.json"));
            using var provider = new HttpOnlineSelectionProvider(endpoint, Path.Combine(root, "new-qa-access.bin"), key);
            OnlineSelectionViewModel CreateVm() => new(provider, store, new SelectionResultSyncService(new FileNameNormalizer()), new SelectionProxyJpegService(new WpfSelectionProxyRenderer(new LibRawDecoder())), Path.Combine(root, "proxies"));
            var vm = CreateVm(); vm.ProjectName = "PSYLOS1 秋冬服装型录"; vm.ClientName = "隔离验收客户"; vm.TargetCountText = "20";
            var created = await vm.CreateForWorkflowAsync(paths, workflow); Assert.IsTrue(created.Succeeded, created.Message);
            await vm.ProjectPage.UploadProxiesAsync(); Assert.AreEqual(paths.Length, vm.ProjectPage.CloudConfirmedCount);
            await vm.ProjectPage.PublishAsync();
            var link = new Uri(vm.ProjectPage.PublishedLink!); var token = link.Fragment[7..]; var pub = link.AbsolutePath.Split('/').Last();
            http.DefaultRequestHeaders.Authorization = new("Bearer", token);
            async Task<JsonElement> Get(string path) { using var response = await http.GetAsync(path); response.EnsureSuccessStatusCode(); return (await response.Content.ReadFromJsonAsync<JsonElement>()); }
            async Task<JsonElement> Send(string path, object value, HttpMethod? method = null) { using var message = new HttpRequestMessage(method ?? HttpMethod.Post, path) { Content = JsonContent.Create(value) }; using var response = await http.SendAsync(message); response.EnsureSuccessStatusCode(); return await response.Content.ReadFromJsonAsync<JsonElement>(); }
            var route = "/v1/client/selection/" + pub; var view = await Get(route); var revision = view.GetProperty("project").GetProperty("revision").GetInt64();
            var assets = (await Get(route + "/assets")).GetProperty("items").EnumerateArray().ToArray();
            Assert.HasCount(paths.Length, assets); Assert.AreEqual(paths.Length, assets.Select(a => a.GetProperty("selectionAssetId").GetGuid()).Distinct().Count());
            for (var i = 0; i < 20; i++)
            {
                var asset = assets[i].GetProperty("selectionAssetId").GetGuid();
                var receipt = await Send(route + "/choices/" + asset, new { selected = true, favorite = false, expectedSelectionVersion = 1, expectedRevision = revision, operationId = "choose-" + i }, HttpMethod.Put);
                revision = receipt.GetProperty("revision").GetInt64();
                if (i < 3) { receipt = await Send(route + "/comments/" + asset, new { customerNote = "保留服装细节 " + i, expectedSelectionVersion = 1, expectedRevision = revision, operationId = "comment-" + i }, HttpMethod.Put); revision = receipt.GetProperty("revision").GetInt64(); }
            }
            var first = await Send(route + "/confirm", new { confirmed = true, confirmationNonce = "confirm-first", expectedSelectionVersion = 1, expectedRevision = revision });
            var database = new PixelTartDatabase(Path.Combine(root, "notifications.sqlite")); await new DatabaseMigrator(database, new DatabaseBackupService(database, Path.Combine(root, "backups"))).MigrateAsync();
            var center = new NotificationCenter(database, TimeSpan.Zero); vm.StartCustomerResultMonitoring(center, TimeSpan.FromHours(1));
            await vm.SynchronizeCustomerConfirmationsAsync(); await vm.SynchronizeCustomerConfirmationsAsync(); await vm.StopCustomerResultMonitoringAsync();
            var saved = await store.LoadAsync(); Assert.AreEqual(workflow, saved.Projects.Single().WorkflowProjectId); Assert.AreEqual(20, saved.FinalResults.Single().Items.Count(a => a.Selected)); Assert.AreEqual(3, saved.FinalResults.Single().Items.Count(a => !string.IsNullOrEmpty(a.CustomerNote))); Assert.HasCount(1, await center.GetHistoryAsync());
            var reopened = CreateVm(); await reopened.RefreshAsync(); await reopened.OpenProjectAsync(reopened.Projects.Single());
            Assert.AreEqual(20, reopened.ProjectPage.SelectedCount);
            await reopened.ProjectPage.CreateSelectedCollectionAsync(); await reopened.ProjectPage.CreateSelectedCollectionAsync();
            Assert.HasCount(1, (await store.LoadAsync()).SelectedCollections);
            SelectionOrganizePreview? opened=null;var toolbox=false;
            reopened.ProjectPage.OpenVerifiedSelection=(batch,compress,current)=>
            {Assert.IsTrue(current());opened=batch;toolbox=compress;return Task.CompletedTask;};
            var open=(RAWSelectionAssistant.Utilities.AsyncRelayCommand)reopened.ProjectPage.OpenSelectedPhotosCommand;
            await open.ExecuteAsync("Studio");Assert.IsNotNull(opened,reopened.ProjectPage.StatusText);Assert.IsFalse(toolbox);
            Assert.AreEqual(workflow,opened.ProjectId);Assert.HasCount(20,opened.Items);
            await open.ExecuteAsync("Compress");Assert.IsTrue(toolbox);
            var destination=Path.Combine(root,"organized");var organizePreview=await reopened.ProjectPage.PreviewSelectedSourcesAsync(destination);
            Assert.IsTrue(organizePreview.CanExecute);Assert.HasCount(20,organizePreview.Items);
            var outputs=await reopened.ProjectPage.CopySelectedSourcesAsync(destination);var repeat=await reopened.ProjectPage.CopySelectedSourcesAsync(destination);
            CollectionAssert.AreEqual(outputs.ToArray(),repeat.ToArray());Assert.HasCount(20,Directory.GetFiles(destination,"*",SearchOption.AllDirectories));
            Assert.IsTrue(organizePreview.Items.All(i=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(i.OutputPath!)))==i.SourceSha256));
            await File.WriteAllTextAsync(outputs[0],"foreign content");var conflict=await reopened.ProjectPage.PreviewSelectedSourcesAsync(destination);Assert.IsFalse(conflict.CanExecute);
            await Assert.ThrowsAsync<InvalidDataException>(()=>reopened.ProjectPage.CopySelectedSourcesAsync(destination));Assert.AreEqual("foreign content",await File.ReadAllTextAsync(outputs[0]));
            var selectedFirst=organizePreview.Items[0];var offline=paths.Select(p=>p==selectedFirst.SourcePath?p+".offline":p).ToArray();
            var models=reopened.ProjectPage.Assets.Select(a=>a.ToModel()).Select(a=>a.Id==selectedFirst.ImageId?a with{LocalSourcePath=a.LocalSourcePath+".offline"}:a).ToArray();
            Assert.IsFalse((await SelectionOrganizeService.PreviewAsync(reopened.ProjectPage.Project!,reopened.ProjectPage.FinalResult!,models)).CanExecute);
            var receiptHandoff=Environment.GetEnvironmentVariable("KITAO_RC8_SELECTION_HANDOFF");
            if(!string.IsNullOrWhiteSpace(receiptHandoff))await File.WriteAllTextAsync(receiptHandoff,JsonSerializer.Serialize(new{projectId=workflow,albumId=reopened.ProjectPage.Project!.Id,selectionVersion=1,selected=organizePreview.Items.Select(i=>new{selectionAssetId=i.ImageId,sourceHash=i.SourceSha256,sourcePath=i.SourcePath}).ToArray()}));
            await reopened.ProjectPage.ReopenCustomerSelectionAsync(); Assert.IsNull(reopened.ProjectPage.FinalResult);
            view = await Get(route); revision = view.GetProperty("project").GetProperty("revision").GetInt64();
            Assert.AreEqual(2, view.GetProperty("project").GetProperty("selectionVersion").GetInt32());
            var changed = await Send(route + "/choices/" + assets[0].GetProperty("selectionAssetId").GetGuid(), new { selected = false, favorite = false, expectedSelectionVersion = 2, expectedRevision = revision, operationId = "v2-change" }, HttpMethod.Put);
            await Send(route + "/confirm", new { confirmed = true, confirmationNonce = "confirm-second", expectedSelectionVersion = 2, expectedRevision = changed.GetProperty("revision").GetInt64() });
            await reopened.ProjectPage.RefreshCustomerResultsAsync(); saved = await store.LoadAsync();
            Assert.AreEqual(19, reopened.ProjectPage.SelectedCount); Assert.HasCount(2, saved.ConfirmationHistory); Assert.AreEqual(20, saved.ConfirmationHistory.First(a => a.SelectionVersion == 1).Items.Count(a => a.Selected));
            Assert.IsTrue(paths.All(p => hashes[p] == Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))));
            var evidence = Environment.GetEnvironmentVariable("KITAO_RC8_SELECTION_EVIDENCE");
            if (!string.IsNullOrWhiteSpace(evidence)) await File.WriteAllTextAsync(evidence, JsonSerializer.Serialize(new { scope = "Real desktop view models, isolated loopback SelectionApi.Server, generated or explicitly supplied fixture photos; no camera/WeChat/native menu claims", sourceCount=paths.Length, distinctSourceHashes=hashes.Values.Distinct().Count(), workflowProjectId=workflow, albumId=saved.Projects.Single().Id, firstSelected=20, secondSelected=19, comments=3, confirmations=saved.ConfirmationHistory.Count, persistedNotifications=(await center.GetHistoryAsync()).Count, sourcesIntact=true, normalProviderAccessOnly=true,logicalCollections=1,organizedFiles=20,duplicateCopySafe=true,foreignOutputPreserved=true,offlineRejected=true }));
        }
        finally
        {
            // This process was created here with an isolated service root; do not enumerate or kill other services.
            if (!service.HasExited) { service.Kill(); await service.WaitForExitAsync(); }
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        }
    });
}
