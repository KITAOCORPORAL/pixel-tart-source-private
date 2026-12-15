using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Services.OnlineSelection;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Utilities;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Utilities;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;

[TestClass,DoNotParallelize]
public sealed class Rc8StudioOutputTests
{
    [TestMethod]
    public Task ExportRegistersDistinctDerivativesAndDeliversOnlyVerifiedOutputs()=>RunSta(async()=>
    {
        var runtime=Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT");
        if (Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME")!="1" || string.IsNullOrEmpty(runtime) ||
            !Path.GetFullPath(runtime).Equals(RAWSelectionAssistant.Core.Utilities.AppDataPaths.Root,StringComparison.OrdinalIgnoreCase))
            Assert.Inconclusive("生产任务测试需要独立的运行数据目录。");
        EnsureTestApplication();
        var external=Environment.GetEnvironmentVariable("KITAO_RC8_STUDIO_CASE");
        var root=external is null ? Directory.CreateTempSubdirectory("rc8-outputs-").FullName : Path.GetFullPath(external);
        var dialogs=new Dialogs(Directory.CreateDirectory(Path.Combine(root,"jpeg")).FullName);
        var project=Guid.NewGuid();var selected=new List<AssetItem>();
        var app=await ApplicationCompositionRoot.CreateAsync();
        try
        {
            var containers=new AssetLibraryContainerService();
            AssetLibraryContainerDescriptor library;
            if(external is null)
            {
                library=await containers.CreateAsync(Path.Combine(root,"test.ptlibrary"),"测试");
                await using var import=new SqliteAssetLibraryRepository(library.DatabasePath);
                for(int i=0;i<3;i++)
                {
                    var camera=Directory.CreateDirectory(Path.Combine(root,"camera"+i)).FullName;
                    var path=Path.Combine(camera,"same.jpg");
                    StudioQuickExport.Encode(BitmapSource.Create(96,64,96,96,PixelFormats.Rgb24,null,Enumerable.Repeat((byte)(80+i*40),96*64*3).ToArray(),288),path,path,StudioExportFormat.Jpeg);
                    var id=(await import.ImportWithIdentitiesAsync([new(path,ComputeContentHash:true)])).Items.Single().AssetId;
                    await import.SaveProjectAssetLinkAsync(new(project,id,"Capture",DateTimeOffset.UtcNow));selected.Add((await import.GetAssetAsync(id))!);
                }
                await app.ProjectRepository.UpsertAsync(new PhotoProjectRecord{Id=project,Name="同名成片回归"});
            }
            else
            {
                Assert.AreEqual("1",Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME"));
                Assert.IsTrue(AppDataPaths.Root.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase));
                using var input=JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root,"input.private.json")));
                var data=input.RootElement;project=data.GetProperty("project").GetGuid();
                library=await containers.OpenAsync(Path.Combine(root,"PSYLOS1.ptlibrary"));
                Assert.AreEqual(data.GetProperty("library").GetGuid(),library.LibraryId);
                await using var source=new SqliteAssetLibraryRepository(library.DatabasePath);
                foreach(var photo in data.GetProperty("photos").EnumerateArray())
                {
                    var item=await source.GetAssetAsync(photo.GetProperty("id").GetGuid());Assert.IsNotNull(item);
                    Assert.AreEqual(photo.GetProperty("sha").GetString()!.ToLowerInvariant(),item.ContentHash!.ToLowerInvariant());
                    Assert.AreEqual(photo.GetProperty("source").GetString(),item.SourcePath);
                    selected.Add(item);
                }
                Assert.HasCount(20,selected);Assert.AreEqual(20,selected.Select(x=>x.AssetId).Distinct().Count());
            }
            await using var repo=new SqliteAssetLibraryRepository(library.DatabasePath);
            var before=await repo.ListProjectAssetLinksAsync(projectId:project);
            var items=selected.Select(t=>new SelectionOrganizeItem(Guid.NewGuid(),t.SourcePath,null,t.FileSize,t.ContentHash,"Ready","")).ToArray();
            var preview=new SelectionOrganizePreview(project,Guid.NewGuid(),1,1,items,items.Sum(x=>x.Bytes),null);
            var batch=await repo.ResolveSelectedSourcesAsync(library,preview);
            CollectionAssert.AreEqual(selected.Select(x=>x.AssetId).ToArray(),batch.Photos.Select(x=>x.AssetId).ToArray());
            await Assert.ThrowsAsync<InvalidDataException>(()=>repo.ResolveSelectedSourcesAsync(library,preview with {ProjectId=Guid.NewGuid()}));
            await Assert.ThrowsAsync<InvalidDataException>(()=>repo.ResolveSelectedSourcesAsync(library,preview with {Items=[items[0] with{SourceSha256=items[1].SourceSha256}]}));
            var versions=new StudioVersionRepository(Path.Combine(root,"versions"));
            ReferenceColorWorkspaceViewModel Open()=>new(dialogs,assetRepositoryFactory:()=>new SqliteAssetLibraryRepository(library.DatabasePath),versionRepository:versions);
            Guid? active;
            using(var edit=Open())
            {
                await edit.OpenProjectPhotosAsync(batch,()=>true);
                var exposure=ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.BasicTone).Single(p=>p.Key=="exposure");
                edit.Editor.SetToolParameter(exposure,0.25);await edit.Editor.ApplyCommand.ExecuteAsync(null);await edit.AnalysisWork;
                edit.SetR53MainVariant();await edit.CreateR53VariantAsync(false);active=edit.ActiveTarget!.ActiveEditVersionId;
                edit.Editor.SetToolParameter(exposure,-0.5);await edit.Editor.ApplyCommand.ExecuteAsync(null);await edit.AnalysisWork;
                await edit.ProjectThumbnailWork;await edit.SaveEditVersionsAsync();await edit.FlushMetadataAsync();
            }
            using var vm=Open();await vm.OpenProjectPhotosAsync(batch,()=>true);await vm.ProjectThumbnailWork;
            Assert.AreEqual(active,vm.ActiveTarget!.ActiveEditVersionId);Assert.HasCount(selected.Count,vm.SelectedTargets.ToArray());
            vm.QuickExportFormat=StudioExportFormat.Jpeg;await vm.ExportSelectedCommand.ExecuteAsync(null);
            Assert.AreEqual(selected.Count,vm.LastRegisteredCount,vm.LastRegistrationError+vm.ExportFailureSummary+vm.StatusText);
            var jpegs=await vm.VerifiedOutputsAsync();Assert.HasCount(selected.Count,jpegs);Assert.AreEqual(selected.Count,jpegs.Distinct().Count());
            var jpegReceipt=await SqliteAssetLibraryRepository.ReadVerifiedStudioOutputAsync(jpegs[0]);
            Assert.AreNotEqual(active,jpegReceipt.EditVersionId);Assert.AreEqual(project,jpegReceipt.ExportProjectId);
            await vm.RegisterOutputsAsync(vm.SelectedTargets.ToArray());Assert.AreEqual(selected.Count,vm.LastRegisteredCount,vm.LastRegistrationError);
            var links=await repo.ListProjectAssetLinksAsync(projectId:project);Assert.HasCount(before.Count+selected.Count,links);
            Assert.AreEqual(selected.Count,links.Count(x=>x.Role=="StudioExport"));
            var delivery=Directory.CreateDirectory(Path.Combine(root,"delivery")).FullName;
            var compression=new BatchCompressionViewModel(app.BatchCompressionCoordinator,new Dialogs(delivery));
            Assert.IsTrue(compression.AcceptWorkflowSelection(project,jpegs),compression.StatusText);
            compression.DestinationDirectory=Directory.CreateDirectory(Path.Combine(root,"compressed")).FullName;
            compression.PreserveMetadata=false;compression.PreserveIccProfile=true;
            await ((AsyncRelayCommand)compression.StartCommand).ExecuteAsync(null);
            await ((AsyncRelayCommand)compression.CreateDeliveryCommand).ExecuteAsync(null);
            var shipped=compression.LastDelivery;Assert.IsNotNull(shipped,compression.StatusText);
            Assert.AreEqual(project,shipped.ProjectId);Assert.AreEqual("DraftOnly",shipped.MailStatus);
            using(var zip=ZipFile.OpenRead(shipped.ZipPath))
            {
                Assert.HasCount(selected.Count,zip.Entries);
                foreach(var entry in zip.Entries)
                {
                    using var stream=entry.Open();using var bytes=new MemoryStream();stream.CopyTo(bytes);bytes.Position=0;
                    Assert.IsGreaterThan(0,BitmapDecoder.Create(bytes,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0].PixelWidth);
                }
            }
            dialogs.Folder=Directory.CreateDirectory(Path.Combine(root,"tiff")).FullName;
            vm.QuickExportFormat=StudioExportFormat.Tiff;await vm.ExportSelectedCommand.ExecuteAsync(null);
            Assert.AreEqual(selected.Count,vm.LastRegisteredCount,vm.LastRegistrationError+vm.ExportFailureSummary+vm.StatusText);
            var tiffs=await vm.VerifiedOutputsAsync();Assert.HasCount(selected.Count,tiffs);
            foreach(var file in tiffs)
            {
                using var stream=File.OpenRead(file);var image=new TiffBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                Assert.IsGreaterThan(0,image.Frames[0].PixelWidth);
            }
            var after=await repo.ListProjectAssetLinksAsync(projectId:project);Assert.HasCount(before.Count+selected.Count*2,after);
            foreach(var item in selected)Assert.AreEqual(item.ContentHash!.ToUpperInvariant(),await ExportRecovery.HashAsync(item.SourcePath));
            if(external is null)
            {
                await File.WriteAllTextAsync(tiffs[0],"changed");await Assert.ThrowsAsync<IOException>(()=>vm.VerifiedOutputsAsync());
                await vm.RegisterOutputsAsync(vm.SelectedTargets.ToArray());Assert.IsNotNull(vm.LastRegistrationError);
                Assert.AreEqual("changed",await File.ReadAllTextAsync(tiffs[0]));
            }
            else
            {
                await using var output=new FileStream(Path.Combine(root,"results.json"),FileMode.CreateNew);
                await JsonSerializer.SerializeAsync(output,new{project,library.LibraryId,selected=selected.Count,verifiedOriginals=selected.Count,jpeg=jpegs.Length,tiff=tiffs.Length,linksAdded=after.Count-before.Count,shipped.Count,shipped.ZipSha256,shipped.ZipBytes,shipped.MailStatus,reopen=true,distinctMainAndActive=true});
            }
        }
        finally
        {
            await app.TaskEngine.StopAsync();Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if(external is null)Directory.Delete(root,true);
        }
    });
    private sealed class Dialogs(string root) : IDialogService
    {
        public string Folder {get;set;}=root;
        public string? ChooseFolder(string t,string? d=null)=>Folder;
        public IReadOnlyList<string> ChooseFiles(string t,string f,bool m=true)=>[];
        public string? ChooseSaveFile(string t,string f,string e,string? n=null)=>null;
        public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> ids)=>null;
        public bool Confirm(string m,string t)=>false; public void ShowInfo(string m){} public void ShowError(string m)=>Assert.Fail(m);
        public HelpAction ShowHelp()=>HelpAction.None; public void ShowFeedback(){} public RawFileEntry? ChooseRawCandidate(IReadOnlyList<RawFileEntry> c)=>null;
        public bool ShowMediaDetails(MediaSelectionItem i,bool a)=>false; public void RevealFile(string p){}
    }
}
