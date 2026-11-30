using System.Xml.Linq;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Core.Services.Export;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;
static partial class Program
{
 static async Task SettleDocument(){if(Vm is not null){await Task.WhenAll(KnownTasks(Vm).Values);await Vm.FlushThumbnailsAsync();}}
 static async Task ViewDocument100()
 {
  if(Scenario!="neutral"&&!Mode.StartsWith("processed",StringComparison.Ordinal))Vm!.Editor.Enabled=false;
  if(Mode.StartsWith("processed",StringComparison.Ordinal)){Vm!.Editor.Enabled=true;Vm.Editor.ViewMode="仿色结果";}
  if(Window is null)Show();await SettleDocument();var viewport=(ColorStudioImageViewport)Page!.FindName("PhotoViewport");viewport.State.SetZoom(1);Vm!.Editor.RequestPreviewZoom(1);await SettleDocument();
  var wait=Stopwatch.StartNew();
  while(Field(Vm.Editor,"_detailRequest") is not null || Vm.Editor.IsBusy ||
      (Mode.StartsWith("processed",StringComparison.Ordinal)&&Scenario!="neutral"&&Vm.Editor.MatchedImage is null))
  {
      if(Vm.Editor.HasError)throw new InvalidOperationException("Preview failed: "+Vm.Editor.StatusText);
      if(wait.Elapsed.TotalSeconds>200)throw new TimeoutException("Pending preview did not settle");
      await Task.Delay(50);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
  }
  await Vm.AnalysisWork;
  if(Math.Abs(viewport.State.Zoom-1)>1e-9)throw new InvalidOperationException("Actual viewport zoom is not 100%");
  if(!viewport.IsVisible||!viewport.IsLoaded||viewport.ActualWidth<=0||Vm.Editor.SourceImage is not{} image||image.PixelWidth!=Vm.ActiveTarget!.RawMaster!.Width||image.PixelHeight!=Vm.ActiveTarget.RawMaster.Height)throw new InvalidOperationException("Visible 100% detail was not established");
  if(Mode.StartsWith("processed",StringComparison.Ordinal)&&Scenario!="neutral"&&(Vm.Editor.MatchedImage is not{} matched||matched.PixelWidth!=image.PixelWidth||matched.PixelHeight!=image.PixelHeight))throw new InvalidOperationException("Processed full-size preview missing");
  Snap("visible-100");
 }
 static async Task RunControlledPairs(JsonElement task)
 {
  if(Scenario!="points"||Orientation!=1||!BitConverter.IsLittleEndian||new FileInfo(Payload).Length!=checked((long)Width*Height*6))throw new InvalidDataException("Expected upright packed RGB48 point recipe");
  string iccHash=task.GetProperty("observationIccSha256").GetString()??throw new InvalidDataException("Missing current ICC hash");
  if(!string.Equals(iccHash,Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Icc))),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("ICC mismatch");
  Decoder=new OwnedReplay();var marker=Path.Combine(Root,"synthetic-replay-marker.raf");await File.WriteAllTextAsync(marker,"Not a RAW file: authorized cache replay only. "+Expected);
  string session=Path.Combine(Root,"saved.ptstudio.json");var dialogs=new DocumentDialogs();Vm=new(dialogs,rawDecoder:Decoder);
  string? expectedMaster=null; var expectedPreview=task.GetProperty("expectedPreviewSha256").GetString() ?? throw new InvalidDataException("Missing independent Core display hash");
  for(int round=1; round<=3; round++)for(int part=1;part<=2;part++)
  {
   string label=$"round-{round}-part-{part}";Snap(label+"-open-start");
   if(round==1&&part==1){await Vm.LoadTargetAsync(marker);await SettleDocument(); if(Vm.ActiveTarget?.RawMaster is null)throw new InvalidOperationException("Missing frozen master");Vm.ActiveTarget.ColorAdjustmentStackSnapshot=Stack();Vm.Editor.ApplyTargetSnapshot(null,null,Vm.ActiveTarget.ColorAdjustmentStackSnapshot,render:false);}
   else {await Vm.LoadSessionAsync(session);await SettleDocument();}
   if(Vm.ActiveTarget?.RawMaster is null)throw new InvalidOperationException("Missing reopened master");Snap(label+"-master-loaded");
   var hash=FloatHash(Vm.ActiveTarget.RawMaster.Image);expectedMaster??=hash;if(expectedMaster!=hash)throw new InvalidOperationException("Master changed");
   Snap(label+"-visible-100-start");await ViewDocument100();if(round==1&&part==1)await Vm.SaveSessionAsync(session);dialogs.DirectoryPath=Path.Combine(Root,label+"-export");Vm.QuickExportFormat=StudioExportFormat.Tiff;
   Snap(label+"-export-start");await Vm.ExportSelectedCommand.ExecuteAsync(null);await SettleDocument();
   if(Vm.ActiveTarget.ExportStatus!=ReferenceExportStatus.Succeeded)throw new InvalidOperationException("Export failed: "+Vm.StatusText);
   var firstPreviewSha=BitmapHash(Vm.Editor.MatchedImage??throw new InvalidOperationException("No matched preview"));if(firstPreviewSha!=expectedPreview)throw new InvalidOperationException("Preview did not match original Core display");
   File.AppendAllText(Path.Combine(Root,"exports.jsonl"),JsonSerializer.Serialize(new{round,part,file=Vm.ActiveTarget.OutputPath,previewHash=firstPreviewSha,masterHash=hash})+"\n");Snap(label+"-export-done");
   await Vm.FlushThumbnailsAsync();var before=KnownTasks(Vm).ToArray();Snap(label+"-before-close");
   if(!Vm.CloseSessionCommand.CanExecute(null))throw new InvalidOperationException("Close unavailable");
   await Vm.CloseSessionCommand.ExecuteAsync(null);
   try{await Task.WhenAll(before.Select(x=>x.Value));}catch(OperationCanceledException){}
   await Vm.FlushThumbnailsAsync();if(Vm.SessionPath!=null||Vm.Targets.Count!=0||Vm.Editor.SourceImage!=null||Vm.Editor.MatchedImage!=null||Vm.ActiveTarget!=null)throw new InvalidOperationException("Close did not clear document");
   Snap(label+"-after-close");
  }
  Vm.Dispose();Page=null;if(Window is not null){Window.Content=null;Window.Close();Window=null;}
  var replay=(OwnedReplay)Decoder;if(replay.OwnedReads!=6||replay.Calls!=6)throw new InvalidOperationException("Product did not select owned decode on every open");
  File.WriteAllText(Path.Combine(Root,"RESULT.json"),JsonSerializer.Serialize(new{classification="CONTROLLED_LEGACY_PRODUCT_HOST_NOT_ORDINARY_EXE",pid=Environment.ProcessId,rounds=3,exports=6,rawDecodes=0,ownedReads=replay.OwnedReads,borrowedReads=replay.Calls-replay.OwnedReads,forcedGc=false,source=typeof(ReferenceColorWorkspaceViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion},Json));
 }
 sealed class OwnedReplay : Replay, IOwnedRgb48Decoder
 {
  public int OwnedReads;
  public Task<OwnedRgb48Decode> DecodeOwnedRgb48Async(string sourcePath, RawToJpegOptions options, CancellationToken cancellationToken=default)=> Task.Run(()=>
  {
   int call=Interlocked.Increment(ref Calls);Interlocked.Increment(ref OwnedReads);Snap("before-owned-ushort-allocation-"+call);
   var values=new ushort[checked(Width*Height*3)];using var file=File.OpenRead(Payload);
   var bytes=MemoryMarshal.AsBytes(values.AsSpan());for(int at=0;at<bytes.Length;){cancellationToken.ThrowIfCancellationRequested();int n=Math.Min(1024*1024,bytes.Length-at);file.ReadExactly(bytes.Slice(at,n));at+=n;}
   if(file.Position!=file.Length||!string.Equals(Expected,Convert.ToHexString(SHA256.HashData(bytes)),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Loaded RGB48 bytes changed");
   Snap("owned-ushort-read-complete-"+call);return OwnedRgb48Decode.FromOwnedArray(Width,Height,values,new RawImageMetadata("FrozenRendered","ZeroRawSubstitute",null,Orientation,"sRGB"));
  },cancellationToken);
 }
 sealed class DocumentDialogs:IDialogService
 {
  public string DirectoryPath {get;set;}=string.Empty;public string? ChooseFolder(string title,string? initialDirectory=null){Directory.CreateDirectory(DirectoryPath);return DirectoryPath;}
  public IReadOnlyList<string> ChooseFiles(string title,string filter,bool multiselect=true)=>[];public string? ChooseSaveFile(string title,string filter,string defaultExtension,string? suggestedFileName=null)=>null;public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> x)=>null;public void ShowInfo(string s){}public void ShowError(string s){}public bool Confirm(string a,string b)=>true;public HelpAction ShowHelp()=>HelpAction.None;public void ShowFeedback(){}public RawFileEntry? ChooseRawCandidate(IReadOnlyList<RawFileEntry>x)=>null;public bool ShowMediaDetails(MediaSelectionItem i,bool b)=>false;public void RevealFile(string p){}
 }
}
