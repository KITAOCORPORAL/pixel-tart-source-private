using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.BatchCompression;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class Rc8PhotographyDeliveryTests
{
    [TestMethod]
    public Task RealCompressionOutputReceiptsCreateOnlyVerifiedZipAndUnsentDraft() => RunSta(async()=>
    {
        var runtime=Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT");
        if (Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME")!="1" || string.IsNullOrEmpty(runtime) ||
            !Path.GetFullPath(runtime).Equals(RAWSelectionAssistant.Core.Utilities.AppDataPaths.Root,StringComparison.OrdinalIgnoreCase))
            Assert.Inconclusive("生产任务测试需要独立的运行数据目录。");
        var root=Directory.CreateTempSubdirectory("rc8-delivery-").FullName;
        var app=await ApplicationCompositionRoot.CreateAsync();
        try
        {
            var project=new PhotoProjectRecord{Name="交付隔离项目"};await app.ProjectRepository.UpsertAsync(project);
            string Source(string dir,byte v){var folder=Path.Combine(root,dir);Directory.CreateDirectory(folder);var path=Path.Combine(folder,"FRAME.jpg");Jpeg(path,v);return path;}
            var paths=new[]{Source("one",23),Source("two",191)};var before=paths.Select(Hash).ToArray();
            var dest=Path.Combine(root,"compressed");Directory.CreateDirectory(dest);var outsider=Path.Combine(dest,"outsider.jpg");Jpeg(outsider,77);var outsideHash=Hash(outsider);
            var drafts=Path.Combine(root,"delivery");Directory.CreateDirectory(drafts);
            var vm=new BatchCompressionViewModel(app.BatchCompressionCoordinator,new DeliveryDialogs(drafts));
            Assert.IsTrue(vm.AcceptWorkflowSelection(project.Id,paths));Assert.AreEqual(project.Id,vm.WorkflowProjectId);
            Assert.IsFalse(vm.AcceptWorkflowSelection(Guid.NewGuid(),paths));Assert.HasCount(2,vm.Items);
            vm.DestinationDirectory=dest;vm.PreserveMetadata=false;vm.PreserveIccProfile=true;
            await ((RAWSelectionAssistant.Utilities.AsyncRelayCommand)vm.StartCommand).ExecuteAsync(null);
            Assert.IsFalse(vm.IsBusy);Assert.AreEqual(100d,vm.Progress,vm.StatusText);Assert.IsTrue(vm.Items.All(x=>x.State==BatchCompressionItemState.Completed));
            Assert.IsTrue(vm.CreateDeliveryCommand.CanExecute(null),vm.StatusText);
            await ((RAWSelectionAssistant.Utilities.AsyncRelayCommand)vm.CreateDeliveryCommand).ExecuteAsync(null);
            var delivery=vm.LastDelivery;Assert.IsNotNull(delivery,vm.StatusText);Assert.AreEqual(project.Id,delivery.ProjectId);Assert.AreEqual(2,delivery.Count);Assert.AreEqual("DraftOnly",delivery.MailStatus);
            var receipt=await app.BatchCompressionCoordinator.GetOutputsAsync(delivery.CompressionTaskId);Assert.IsNotNull(receipt);Assert.HasCount(2,receipt.Files);
            Assert.HasCount(2, delivery.Entries);
            foreach (var file in receipt.Files)
            {
                var entry = delivery.Entries.Single(e => e.Sequence == file.Sequence);
                Assert.IsTrue(file.HasBoundSource);
                Assert.AreEqual(before[file.Sequence], file.SourceSha256);
                Assert.AreEqual(new FileInfo(file.SourcePath).Length, file.SourceBytes);
                Assert.AreEqual(file.SourceSha256, entry.SourceSha256);
                Assert.AreEqual(file.Sha256, entry.CompressedSha256);
                Assert.AreEqual($"{file.Sequence + 1:0000}.jpg", entry.EntryName);
            }
            using(var zip=ZipFile.OpenRead(delivery.ZipPath))
            {
                Assert.HasCount(2,zip.Entries);Assert.IsTrue(zip.Entries.All(e=>e.FullName.EndsWith(".jpg") && !e.FullName.Contains("FRAME") && !e.FullName.Contains("outsider")));
                for(var i=0;i<zip.Entries.Count;i++){using var input=zip.Entries[i].Open();Assert.AreEqual(receipt.Files.OrderBy(f=>f.Sequence).ElementAt(i).Sha256,Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant());}
            }
            foreach(var file in receipt.Files){using var stream=File.OpenRead(file.OutputPath);var d=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);Assert.AreEqual(320,d.Frames[0].PixelWidth);}
            var eml=File.ReadAllText(delivery.MailDraftPath!);StringAssert.Contains(eml,"X-Unsent: 1");Assert.DoesNotContain("To:",eml);Assert.DoesNotContain(root,eml);
            var header="Content-Disposition: attachment; filename=\"photos.zip\"\r\nContent-Transfer-Encoding: base64\r\n\r\n";
            var base64=eml.Split(header,StringSplitOptions.None)[1].Split("--GuangJing_",StringSplitOptions.None)[0];
            CollectionAssert.AreEqual(File.ReadAllBytes(delivery.ZipPath),Convert.FromBase64String(base64));
            CollectionAssert.AreEqual(before,paths.Select(Hash).ToArray());Assert.AreEqual(outsideHash,Hash(outsider));
            var firstHash=Hash(delivery.ZipPath);await ((RAWSelectionAssistant.Utilities.AsyncRelayCommand)vm.CreateDeliveryCommand).ExecuteAsync(null);
            Assert.AreNotEqual(delivery.Id,vm.LastDelivery!.Id);Assert.AreEqual(firstHash,Hash(delivery.ZipPath));
            File.WriteAllBytes(receipt.Files[0].OutputPath,[1,2,3]);
            await Assert.ThrowsAsync<InvalidDataException>(()=>new PhotographyDeliveryService(Path.Combine(root,"history")).CreateAsync(receipt,drafts,"测试"));
            Assert.IsFalse(vm.AcceptWorkflowSelection(Guid.NewGuid(),paths));vm.ClearBatchCommand.Execute(null);Assert.IsTrue(vm.AcceptWorkflowSelection(Guid.NewGuid(),paths));
        }
        finally{await app.TaskEngine.StopAsync();Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();Directory.Delete(root,true);}
    });
    private static string Hash(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();}
    private static void Jpeg(string path,byte value)
    {
        var pixels=Enumerable.Range(0,320*240*3).Select(i=>(byte)((i+value)%251)).ToArray();var image=BitmapSource.Create(320,240,96,96,PixelFormats.Rgb24,null,pixels,960);image.Freeze();
        var e=new JpegBitmapEncoder{QualityLevel=92};e.Frames.Add(BitmapFrame.Create(image));using var f=File.Create(path);e.Save(f);
    }
    private sealed class DeliveryDialogs(string path):IDialogService
    {
        public IReadOnlyList<string> ChooseFiles(string title,string filter,bool multiselect)=>[];
        public string? ChooseFolder(string title,string? initialDirectory=null)=>path;
        public string? ChooseSaveFile(string title,string filter,string defaultExtension,string? suggestedFileName=null)=>null;
        public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> currentToolIds)=>currentToolIds;
        public void ShowInfo(string message){}public void ShowError(string message){}public bool Confirm(string message,string title)=>true;
        public HelpAction ShowHelp()=>HelpAction.None;public void ShowFeedback(){}public RawFileEntry? ChooseRawCandidate(IReadOnlyList<RawFileEntry> candidates)=>null;
        public bool ShowMediaDetails(MediaSelectionItem item,bool showAdvancedDetails)=>false;public void RevealFile(string path){}
    }
}
