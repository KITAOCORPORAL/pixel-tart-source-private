using System.Diagnostics;using System.IO;using System.Text;using System.Runtime.InteropServices;using System.Windows.Automation;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
internal static partial class Driver
{
 [DllImport("user32",EntryPoint="GetUserObjectInformationW",ExactSpelling=true)] static extern bool DesktopFlag(nint h,int i,out int value,int n,out int used);
 static string Hash(string p)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)));
 static void Visible(string id)=>InvokeVisibleId(id,ControlType.Button);
 static void Field(string id,string text){var e=Wait(x=>Name(x,id)&&x.Current.ControlType==ControlType.Edit,"field "+id);((ValuePattern)e.GetCurrentPattern(ValuePattern.Pattern)).SetValue(text);}
 static void NamedButton(string name){var e=Wait(x=>x.Current.Name==name&&x.Current.ControlType==ControlType.Button&&!x.Current.IsOffscreen,"visible "+name);ThreadPool.QueueUserWorkItem(_=>{try{((InvokePattern)e.GetCurrentPattern(InvokePattern.Pattern)).Invoke();}catch(Exception ex){Log(ex.GetType().Name);}});}
 static void Picker(string path,int expected,string key)
 {
  nint dialog=0,edit=0,ok=0;
  Until(()=>{dialog=Windows().FirstOrDefault(h=>Cls(h)=="#32770");if(dialog==0)return false;EnumChildWindows(dialog,(h,_)=>{if(Cls(h)=="Edit")for(var at=h;at!=0&&at!=dialog;at=GetParent(at))if(GetDlgCtrlID(at)==expected){edit=h;break;}if(Cls(h)=="Button"&&GetDlgCtrlID(h)==1)ok=h;return true;},0);return edit!=0&&ok!=0;},"owned native picker "+key,25);
  GetWindowThreadProcessId(dialog,out var pid);if(pid!=app.Id||!Windows().Contains(dialog))throw new IOException("Unowned dialog");
  if(SendMessageTimeout(edit,12,0,path,2,2000,out _)==0)throw new IOException("Native field timeout");var text=new StringBuilder(4096);ReadText(edit,13,text.Capacity,text,2,1000,out _);if(text.ToString()!=path)throw new IOException("Native field mismatch");
  Write(key+"-picker.json",new{pid,dialogClass=Cls(dialog),editControl=expected,confirmControl=GetDlgCtrlID(ok),owned=true,pathVerified=true,method="Native WM_SETTEXT readback + WM_COMMAND IDOK, only owned PID and desktop"});
  if(!PostMessage(dialog,0x111,1,ok))throw new IOException("Native confirmation failed");Thread.Sleep(700);if(Windows().Contains(dialog))PostMessage(dialog,0x111,1,ok);Until(()=>!Windows().Contains(dialog),"native picker closed",20);
 }
 [STAThread] static int Main(string[] args)
 {
  root=Path.GetFullPath(args[0]);executable=Path.GetFullPath(args[1]);desktop=GetThreadDesktop(GetCurrentThreadId());
  if(!DesktopName(desktop).StartsWith("KitaoQA_")||DesktopName(desktop)!=Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")||!DesktopFlag(desktop,6,out var input,4,out _)||input!=0)return 4;
  bool reopen=args.Length>2&&args[2]=="reopen";if(Directory.Exists(root)&&!reopen)return 5;if(reopen&&!File.Exists(P("RESULT.json")))return 7;Directory.CreateDirectory(root);foreach(var name in new[]{"runtime","local","temp"})Directory.CreateDirectory(P(name));
  if(FileVersionInfo.GetVersionInfo(executable).ProductVersion!="2.3.0+d5f856a8d6bebf41e4a9148be0aac1747d397f71")return 6;
  var seed=P("synthetic-alpha.png");if(!reopen){var pixels=new byte[64*48*4];for(int y=8;y<40;y++)for(int x=8;x<56;x++){int i=(y*64+x)*4;pixels[i]=30;pixels[i+1]=90;pixels[i+2]=230;pixels[i+3]=255;}var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(64,48,96,96,PixelFormats.Bgra32,null,pixels,256)));using(var f=new FileStream(seed,FileMode.CreateNew))png.Save(f);}var sourceHash=Hash(seed);
  var start=new ProcessStartInfo(executable){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(executable)!};foreach(var key in start.Environment.Keys.Where(k=>k.StartsWith("PIXELTART_")||k.StartsWith("PIXEL_TART_")||k.StartsWith("KITAO_")||k.StartsWith("SONY_")||k=="DOTNET_STARTUP_HOOKS").ToArray())start.Environment.Remove(key);
  start.Environment["PIXEL_TART_ISOLATED_RUNTIME"]="1";start.Environment["PIXEL_TART_ISOLATED_RUNTIME_ROOT"]=P("runtime");start.Environment["LOCALAPPDATA"]=P("local");start.Environment["TEMP"]=start.Environment["TMP"]=P("temp");
  app=Process.Start(start)!;Write(reopen?"reopen-launch.json":"launch.json",new{app.Id,createdUtc=app.StartTime.ToUniversalTime(),version=FileVersionInfo.GetVersionInfo(executable).ProductVersion,sha256=Hash(executable),nonInputDesktop=true});var guard=new Thread(()=>Guard(reopen?"canvas-reopen":"canvas",app)){IsBackground=true};guard.Start();bool passed=false;
  try{
   if(!reopen){Wait(x=>Name(x,"AssetLibraryNavigationButton"),"navigation",90);Visible("AssetLibraryNavigationButton");NamedButton("新建素材库");Field("NewAssetLibraryNameInput","CanvasNativeQA");Visible("NewAssetLibraryChooseLocationButton");Picker(root,1152,"library-folder");Visible("NewAssetLibraryCreateButton");Until(()=>Directory.Exists(P("CanvasNativeQA.ptlibrary")),"isolated library created",30);
   Visible("AssetLibraryMore");var newCanvas=Wait(x=>Name(x,"AssetNewFreeCanvas")&&!x.Current.IsOffscreen,"new canvas menu");((InvokePattern)newCanvas.GetCurrentPattern(InvokePattern.Pattern)).Invoke();Wait(x=>Name(x,"CanvasExport")&&!x.Current.IsOffscreen,"canvas export visible");NamedButton("导入");Picker(seed,1148,"import");Thread.Sleep(1500);Visible("CanvasSave");Thread.Sleep(700);}else{Wait(x=>Name(x,"AssetLibraryNavigationButton"),"navigation",90);Visible("AssetLibraryNavigationButton");Visible("AssetLibraryMore");var menu=Wait(x=>x.Current.Name=="打开已保存画布"&&!x.Current.IsOffscreen,"saved canvas menu");((InvokePattern)menu.GetCurrentPattern(InvokePattern.Pattern)).Invoke();var choice=Wait(x=>x.Current.ControlType==ControlType.MenuItem&&x.Current.Name=="自由画布"&&!x.Current.IsOffscreen,"saved document");((InvokePattern)choice.GetCurrentPattern(InvokePattern.Pattern)).Invoke();Wait(x=>Name(x,"CanvasExport")&&!x.Current.IsOffscreen,"reopened canvas");Thread.Sleep(800);}
   var output=P(reopen?"native-reopened.png":"native-transparent.png");if(File.Exists(output))throw new IOException("Output exists");Visible("CanvasExport");Picker(output,1001,reopen?"reopen-export":"export");Until(()=>File.Exists(output),"export written",30);
   BitmapFrame bitmap;using(var f=File.OpenRead(output))bitmap=BitmapFrame.Create(f,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);var bgra=new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);var bytes=new byte[bgra.PixelWidth*bgra.PixelHeight*4];bgra.CopyPixels(bytes,bgra.PixelWidth*4,0);long clear=0,solid=0;for(int i=3;i<bytes.Length;i+=4){if(bytes[i]==0)clear++;else solid++;}if(clear==0||solid==0)throw new InvalidDataException("Alpha regions missing");if(Hash(seed)!=sourceHash)throw new IOException("Synthetic source changed");
   if(reopen&&Hash(output)!=Hash(P("native-transparent.png")))throw new InvalidDataException("Independent native output differs");Write(reopen?"REOPEN.json":"RESULT.json",new{status="PASS",sourceCommit="d5f856a8d6bebf41e4a9148be0aac1747d397f71",ordinaryExe=true,nonInputDesktop=true,nativeExportButton=true,nativeSystemSaveDialog=true,width=bitmap.PixelWidth,height=bitmap.PixelHeight,transparentPixels=clear,nonTransparentPixels=solid,outputSha256=Hash(output),sourceUnchanged=true,iccContexts=bitmap.ColorContexts?.Count??0,scope="Actual visible product actions through native UIA and owned Win32 file picker, synthetic isolated project. No physical input or DPI claim."});passed=true;
  }catch(Exception e){Write(reopen?"REOPEN_FAILURE.json":"FAILURE.json",new{status="FAIL",phase,error=e.GetType().Name,message=e.Message});Log(e.ToString());}
  finally{if(!app.HasExited){foreach(var h in Windows().Where(h=>Cls(h)=="#32770").ToArray())PostMessage(h,0x111,2,0);Thread.Sleep(500);var main=Find(x=>Name(x,"关闭窗口")&&x.Current.ControlType==ControlType.Button);if(main is not null)((InvokePattern)main.GetCurrentPattern(InvokePattern.Pattern)).Invoke();}guard.Join();}
  return passed?0:1;
 }
}
