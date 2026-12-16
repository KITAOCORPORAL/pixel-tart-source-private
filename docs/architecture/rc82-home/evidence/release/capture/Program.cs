using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Automation;
class Program
{
 delegate bool Visit(nint h,nint p);
 [DllImport("user32")]static extern nint GetThreadDesktop(uint id);
 [DllImport("kernel32")]static extern uint GetCurrentThreadId();
 [DllImport("user32")]static extern bool EnumDesktopWindows(nint d,Visit v,nint p);
 [DllImport("user32")]static extern uint GetWindowThreadProcessId(nint h,out int pid);
 [DllImport("user32")]static extern bool IsWindowVisible(nint h);
 static void Until(Func<bool> ready,string why){var t=Stopwatch.StartNew();while(t.Elapsed.TotalSeconds<45){if(ready())return;Thread.Sleep(100);}throw new TimeoutException(why);}
 [STAThread]static int Main(string[]args)
 {
  var root=Path.GetFullPath(args[0]);var exe=Path.GetFullPath(args[1]);Process? app=null;AutomationElement? close=null;
  try
  {
   if(Directory.Exists(root))throw new IOException("Fresh runtime required");Directory.CreateDirectory(root);foreach(var name in new[]{"runtime","local","temp"})Directory.CreateDirectory(Path.Combine(root,name));
   File.WriteAllText(Path.Combine(root,"runtime/settings.json"),"{\"LastPrimaryPage\":\"Workbench\",\"OnboardingVersion\":1,\"OnboardingLegacyUser\":true,\"OnboardingUpgradeOfferShown\":true,\"Weather\":{\"Enabled\":false,\"AutoRefreshEnabled\":false}}");
   var si=new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)!};
   foreach(var key in si.Environment.Keys.Where(k=>k.StartsWith("PIXELTART_",StringComparison.OrdinalIgnoreCase)||k.StartsWith("PIXEL_TART_",StringComparison.OrdinalIgnoreCase)||k.StartsWith("KITAO_",StringComparison.OrdinalIgnoreCase)||k.StartsWith("SONY_",StringComparison.OrdinalIgnoreCase)||k.StartsWith("ARCH_",StringComparison.OrdinalIgnoreCase)||k=="DOTNET_STARTUP_HOOKS").ToArray())si.Environment.Remove(key);
   si.Environment["PIXEL_TART_ISOLATED_RUNTIME"]="1";si.Environment["PIXEL_TART_ISOLATED_RUNTIME_ROOT"]=Path.Combine(root,"runtime");si.Environment["LOCALAPPDATA"]=Path.Combine(root,"local");si.Environment["TEMP"]=si.Environment["TMP"]=Path.Combine(root,"temp");si.Environment["KITAO_QA_CREATED_DESKTOP"]=Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP");si.Environment["ARCH_CAPTURE_ROOT"]=root;si.Environment["DOTNET_STARTUP_HOOKS"]=Path.GetFullPath(args[2]);
   if(!si.Environment["KITAO_QA_CREATED_DESKTOP"]!.StartsWith("KitaoQA_"))throw new InvalidOperationException("Private desktop required");
   var started=DateTime.UtcNow;app=Process.Start(si)!;var desktop=GetThreadDesktop(GetCurrentThreadId());
   Until(()=>{EnumDesktopWindows(desktop,(h,_)=>{GetWindowThreadProcessId(h,out var pid);if(pid!=app.Id||!IsWindowVisible(h))return true;try{var ui=AutomationElement.FromHandle(h);var wb=ui.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"WorkbenchRoot"));close=ui.FindAll(TreeScope.Descendants,new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),new PropertyCondition(AutomationElement.NameProperty,"关闭窗口"))).Cast<AutomationElement>().FirstOrDefault(x=>!x.Current.IsOffscreen&&x.Current.IsEnabled);if(wb is not null&&!wb.Current.IsOffscreen&&close is not null)return false;}catch(ElementNotAvailableException){}return true;},0);return close!=null;},"Workbench did not appear");
   File.WriteAllText(Path.Combine(root,"capture.txt"),"workbench");Until(()=>File.Exists(Path.Combine(root,"workbench.png")),"No read-only WPF screenshot");var closeTime=Stopwatch.StartNew();((InvokePattern)close!.GetCurrentPattern(InvokePattern.Pattern)).Invoke();if(!app.WaitForExit(30000)||app.ExitCode!=0)throw new IOException("Normal close failed");
   File.WriteAllText(Path.Combine(root,"result.json"),JsonSerializer.Serialize(new{status="PASS",source=FileVersionInfo.GetVersionInfo(exe).ProductVersion,pid=app.Id,createdUtc=app.StartTime.ToUniversalTime(),exitCode=app.ExitCode,normalCloseMs=closeTime.Elapsed.TotalMilliseconds,ordinarySelfContainedExe=true,nonInputDesktop=true,readOnlyCaptureHook=true,workbenchVisible=true}));return 0;
  }
  catch(Exception e){File.WriteAllText(Path.Combine(root,"failure.private.txt"),e.ToString());return 1;}
  finally{if(app is not null&&!app.HasExited&&close is not null)try{((InvokePattern)close.GetCurrentPattern(InvokePattern.Pattern)).Invoke();app.WaitForExit(10000);}catch{}}
 }
}