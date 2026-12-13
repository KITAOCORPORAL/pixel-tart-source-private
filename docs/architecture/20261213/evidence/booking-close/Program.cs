using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using RAWSelectionAssistant;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.ViewModels;

static class Program
{
 [DllImport("user32")]static extern nint GetThreadDesktop(uint id);
 [DllImport("kernel32")]static extern uint GetCurrentThreadId();
 [DllImport("user32",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformation(nint h,int i,StringBuilder b,int n,out int used);
 [STAThread]static int Main(string[] args)
 {
  if(args.Length!=3)return 2;var product=Path.GetFullPath(args[0]);var tests=Path.GetFullPath(args[1]);var root=Path.GetFullPath(args[2]);
  var desk=new StringBuilder(256);GetUserObjectInformation(GetThreadDesktop(GetCurrentThreadId()),2,desk,512,out _);
  if(!desk.ToString().StartsWith("KitaoQA_")||desk.ToString()!=Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP"))return 3;
  if(Directory.Exists(root))return 4;Directory.CreateDirectory(root);
  Environment.SetEnvironmentVariable("PIXEL_TART_HUMAN_ACCEPTANCE",null);Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME","1");Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT",root);
  foreach(var name in new[]{"LOCALAPPDATA","APPDATA","TEMP","TMP"}){var path=Path.Combine(root,name);Directory.CreateDirectory(path);Environment.SetEnvironmentVariable(name,path);}
  AssemblyLoadContext.Default.Resolving+=(_,name)=>{foreach(var dir in new[]{product,tests}){var p=Path.Combine(dir,name.Name+".dll");if(File.Exists(p))return AssemblyLoadContext.Default.LoadFromAssemblyPath(p);}return null;};
  var dispatcher=Dispatcher.CurrentDispatcher;SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));int code=2;
  dispatcher.BeginInvoke(async()=>{try{await Run(product,tests,root);code=0;}catch(Exception e){File.WriteAllText(Path.Combine(root,"ERROR.json"),JsonSerializer.Serialize(new{errorType=e.GetType().Name,innerType=e.InnerException?.GetType().Name}));Console.WriteLine(e.GetType().Name+" "+e.InnerException?.GetType().Name);}finally{dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);}});
  Dispatcher.Run();return code;
 }
 [MethodImpl(MethodImplOptions.NoInlining)]static async Task Run(string product,string tests,string root)
 {
  var application=new App();application.InitializeComponent();application.ShutdownMode=ShutdownMode.OnExplicitShutdown;
  var testAssembly=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(tests,"RAWSelectionAssistant.WpfTests.dll"));
  var owner=testAssembly.GetType("RAWSelectionAssistant.WpfTests.BookingCalendarSafetyClosureTests",true)!;
  object Make(string name)=>Activator.CreateInstance(owner.GetNestedType(name,BindingFlags.NonPublic)!,true)!;
  var create=owner.GetMethod("CreateEditorAsync",BindingFlags.NonPublic|BindingFlags.Static)!;
  var open=typeof(MainWindow).GetMethod("ViewModel_EditorRequested",BindingFlags.NonPublic|BindingFlags.Instance)!;
  var active=typeof(MainWindow).GetField("_activeBookingEditor",BindingFlags.NonPublic|BindingFlags.Instance)!;
  var source=Path.Combine(root,"synthetic-shoot-plan.txt");await File.WriteAllTextAsync(source,"synthetic booking document; preserve original");
  string Hash()=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source))).ToLowerInvariant();var original=Hash();var writeTime=File.GetLastWriteTimeUtc(source);
  var results=new List<object>();
  foreach(var documentOnly in new[]{false,true})
  {
   var dialogs=Make("DialogStub");var confirm=dialogs.GetType().GetProperty("ConfirmResult")!;confirm.SetValue(dialogs,false);var workflow=Make("DocumentWorkflowStub");
   var task=(Task<ShootBookingEditorViewModel>)create.Invoke(null,[dialogs,documentOnly?workflow:null])!;var editor=await task;
   if(documentOnly)await editor.Documents!.HandleDroppedFilesAsync([source],BookingDocumentLinkMode.Reference);else editor.Title="保留的未保存标题";
   var title=editor.Title;var window=new MainWindow();bool closed=false;window.Closed+=(_,_)=>closed=true;window.Show();await window.Dispatcher.InvokeAsync(window.UpdateLayout,DispatcherPriority.ApplicationIdle);
   open.Invoke(window,[null,new BookingEditorRequestEventArgs(editor,documentOnly?BookingEditorPresentation.QuickEdit:BookingEditorPresentation.FullPlanning)]);
   if(!editor.HasUnsavedChanges)throw new InvalidOperationException("No real unsaved editor state");
   window.Close();var pending=window.PendingClose??throw new InvalidOperationException("OnClosing did not queue PendingClose");await pending.WaitAsync(TimeSpan.FromSeconds(10));await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   var intact=!closed&&window.IsVisible&&window.IsEnabled&&ReferenceEquals(active.GetValue(window),editor)&&editor.Title==title&&editor.HasUnsavedChanges;
   editor.Title=title+" · 仍可编辑";var editable=editor.Title.EndsWith("仍可编辑");
   var docSafe=Hash()==original&&File.GetLastWriteTimeUtc(source)==writeTime;
   var prompts=(int)dialogs.GetType().GetProperty("ConfirmCount")!.GetValue(dialogs)!;
   var mutations=(int)workflow.GetType().GetProperty("MutationCalls")!.GetValue(workflow)!;
   // Only the two synthetic editor instances are discarded for normal cleanup.
   confirm.SetValue(dialogs,true);window.Close();if(window.PendingClose is{} cleanup)await cleanup.WaitAsync(TimeSpan.FromSeconds(10));
   await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   var cleanupClosed=closed;
   results.Add(new{scenario=documentOnly?"document-draft-only":"unsaved-title",pendingCloseCompleted=pending.IsCompletedSuccessfully,refusalPreservedLiveEditor=intact,stillEditable=editable,sourceContentAndTimestampUnchanged=docSafe,discardPromptsBeforeCleanup=prompts,documentMutationCalls=mutations,cleanupClosed});
   if(!intact||!editable||!docSafe||prompts!=1||mutations!=0||!cleanupClosed)throw new InvalidOperationException("Close safety contract failed");
  }
  var version=typeof(MainWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
  var report=new{status="PASS",productVersion=version,productDllSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(product,"KitaoPhotoSelector.dll")))) .ToLowerInvariant(),testDllSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(tests,"RAWSelectionAssistant.WpfTests.dll")))).ToLowerInvariant(),cases=results,sourceSha256=original,scope="Actual initialized WPF App resources and MainWindow constructor, Show and Window.Close -> OnClosing -> PendingClose, original test editor/dialog/workflow stubs. Private non-input QA desktop; application startup may initialize its own new isolated database.",limitations="Original two reflected empty-handler tests remain FAIL. This supplemental lifecycle test does not replace them or claim whole-product acceptance; editor services remain original synthetic test stubs."};
  File.WriteAllText(Path.Combine(root,"RESULT.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine(JsonSerializer.Serialize(report));
 }
}
