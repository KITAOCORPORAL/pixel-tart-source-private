using System.IO;
using System.Runtime.InteropServices;
using System.Text;
namespace RAWSelectionAssistant.WpfTests;

// Only the already-created test process on its owned non-input desktop is addressable.
// A common dialog may not implement UIA Invoke reliably; native IDOK is the real dialog action.
internal static class CanvasSaveDialogFixture
{
 delegate bool EnumProc(nint window,nint parameter);
 [DllImport("user32")]static extern bool EnumThreadWindows(uint thread,EnumProc callback,nint parameter);
 [DllImport("user32")]static extern bool EnumChildWindows(nint window,EnumProc callback,nint parameter);
 [DllImport("user32")]static extern uint GetWindowThreadProcessId(nint window,out uint process);
 [DllImport("user32",CharSet=CharSet.Unicode)]static extern int GetClassName(nint window,StringBuilder name,int count);
 [DllImport("user32")]static extern int GetDlgCtrlID(nint window);
 [DllImport("user32")]static extern nint GetWindow(nint window,uint command);
 [DllImport("user32")]static extern nint GetParent(nint window);
 [DllImport("user32")]static extern bool IsWindow(nint window);
 [DllImport("user32")]static extern bool IsWindowEnabled(nint window);
 [DllImport("user32")]static extern bool PostMessage(nint window,uint message,nint wparam,nint lparam);
 [DllImport("user32",CharSet=CharSet.Unicode)]static extern nint SendMessageTimeout(nint window,uint message,nint wparam,string text,uint flags,uint timeout,out nint result);
 [DllImport("user32",EntryPoint="SendMessageTimeoutW",CharSet=CharSet.Unicode)]static extern nint ReadText(nint window,uint message,nint count,StringBuilder text,uint flags,uint timeout,out nint result);
 [DllImport("kernel32",EntryPoint="CreateFileW",CharSet=CharSet.Unicode,SetLastError=true)]static extern Microsoft.Win32.SafeHandles.SafeFileHandle OpenDirectory(string path,uint access,uint share,nint security,uint mode,uint flags,nint template);
 [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)]static extern uint GetFinalPathNameByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file,StringBuilder path,uint size,uint flags);
 static string Class(nint h){var s=new StringBuilder(256);GetClassName(h,s,s.Capacity);return s.ToString();}
 public static string ResolveOutput(string output)
 {
  var full=Path.GetFullPath(output);var parent=Path.GetDirectoryName(full)!;
  if(!Directory.Exists(parent)||File.Exists(full))throw new IOException("Existing isolated parent and a fresh output are required.");
  var approved=Environment.GetEnvironmentVariable("KITAO_FAVORITES_ACCEPTANCE_ROOT");
  if(Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME")!="1"||string.IsNullOrWhiteSpace(approved))
      throw new IOException("An explicit isolated Canvas acceptance root is required.");
  string NativeDirectory(string directory)
  {
      using var handle=OpenDirectory(directory,0,7,0,3,0x02000000,0);
      if(handle.IsInvalid)throw new IOException("Cannot open isolated output directory.");
      var text=new StringBuilder(32768);var count=GetFinalPathNameByHandle(handle,text,(uint)text.Capacity,0);
      if(count==0||count>=text.Capacity)throw new IOException("Cannot resolve native isolated path.");
      var value=text.ToString();return value.StartsWith(@"\\?\")?value[4..]:value;
  }
  var root=Path.GetFullPath(approved).TrimEnd(Path.DirectorySeparatorChar);
  if(!full.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
      throw new IOException("Canvas output is outside the approved fixture root.");
  var actualRoot=NativeDirectory(root).TrimEnd(Path.DirectorySeparatorChar);
  var path=NativeDirectory(parent);
  if(!path.StartsWith(actualRoot+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&!path.Equals(actualRoot,StringComparison.OrdinalIgnoreCase))
      throw new IOException("Resolved Canvas output escaped its approved fixture root.");
  return Path.Combine(path,Path.GetFileName(full));
 }
 public static object Save(nint owner,string output)
 {
  var thread=GetWindowThreadProcessId(owner,out var process);Assert.AreEqual((uint)Environment.ProcessId,process,"Exact test process owner");
  nint dialog=0,edit=0,button=0;var completed=false;
  try
  {
   var deadline=DateTime.UtcNow.AddSeconds(20);
   while(DateTime.UtcNow<deadline&&(edit==0||button==0))
   {
    EnumThreadWindows(thread,(h,_)=>{GetWindowThreadProcessId(h,out var pid);if(pid==process&&Class(h)=="#32770"&&GetWindow(h,4)==owner)dialog=h;return true;},0);
    if(dialog!=0)EnumChildWindows(dialog,(h,_)=>
    {
     GetWindowThreadProcessId(h,out var pid);if(pid!=process)return true;
     if(Class(h)=="Edit")for(var p=h;p!=0&&p!=dialog;p=GetParent(p))if(GetDlgCtrlID(p)==1001){edit=h;break;}
     if(Class(h)=="Button"&&GetDlgCtrlID(h)==1)button=h;return true;
    },0);
    if(edit==0||button==0)Thread.Sleep(40);
   }
   Assert.AreNotEqual(nint.Zero,dialog,"Owned system SaveFileDialog");Assert.AreNotEqual(nint.Zero,edit,"Native filename edit under control1001");Assert.AreNotEqual(nint.Zero,button,"Native IDOK");
   Assert.IsTrue(IsWindowEnabled(dialog)&&IsWindowEnabled(button));
   if(SendMessageTimeout(edit,12,0,output,2,2000,out _)==0)throw new IOException("Native path set timed out.");
   var value=new StringBuilder(32768);if(ReadText(edit,13,value.Capacity,value,2,2000,out _)==0||value.ToString()!=output)throw new IOException("Native filename readback differs.");
   Assert.IsTrue(PostMessage(dialog,0x111,1,button),"Post IDOK only to this owned save dialog");
   deadline=DateTime.UtcNow.AddSeconds(20);while(IsWindow(dialog)&&DateTime.UtcNow<deadline)Thread.Sleep(40);
   Assert.IsFalse(IsWindow(dialog),"SaveFileDialog closed after explicit confirmation");completed=true;
   return new{pid=process,ownerThread=thread,dialogClass="#32770",fileNameId=1001,saveId=1,pathVerified=true,absoluteNativePath=true,sameTestProcess=true,ownedByExactMainWindow=true,method="Native WM_SETTEXT readback + WM_COMMAND IDOK; original CanvasExport UIA action retained"};
  }
  finally
  {
   if(!completed&&dialog!=0&&IsWindow(dialog)){GetWindowThreadProcessId(dialog,out var pid);if(pid==process)PostMessage(dialog,0x111,2,0);}
  }
 }
}