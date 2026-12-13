using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;

internal static partial class Driver
{
    static void RunMiddle()
    {
        Write("rc5-fresh-ready.json",new {workflowProjectId=Doc(work).GetProperty("workflowProjectId").GetGuid(),projectName=NameOfProject,work,sourceA=SourcePath("A"),sourceB=SourcePath("B")});
        var script=Environment.GetEnvironmentVariable("GJ_RC5_MIDDLE_SCRIPT");
        if(!string.IsNullOrWhiteSpace(script))
        {
            var start=new ProcessStartInfo("pwsh"){UseShellExecute=false,CreateNoWindow=true};
            start.ArgumentList.Add("-NoProfile");start.ArgumentList.Add("-File");start.ArgumentList.Add(Path.GetFullPath(script));
            start.ArgumentList.Add("-Case");start.ArgumentList.Add(root);start.ArgumentList.Add("-Product");start.ArgumentList.Add(executable);
            using var child=Process.Start(start)!;
            if(!child.WaitForExit(30*60*1000))throw new TimeoutException("Middle stage remains running; case retained. Resume using rc5-selection only after checking its actual state.");
            if(child.ExitCode!=0)throw new IOException("Middle stage failed; original case retained for recovery.");
        }
        if(Environment.GetEnvironmentVariable("GJ_RC5_WAIT_MIDDLE")=="1")
        {
            var timer=Stopwatch.StartNew();
            while(!File.Exists(P("rc5-shots-done.json")))
            {
                if(File.Exists(P("rc5-shots-failed.json")))throw new IOException("Middle stage failure receipt; case retained.");
                if(timer.Elapsed.TotalMinutes>30)throw new TimeoutException("No middle-stage completion receipt in 30 minutes; case retained.");
                Thread.Sleep(500);
            }
        }
    }

    static void Rc5ReopenCopy()
    {
        Click("PrimaryNavigationOnlineSelection");
        Click("OnlineOpenProject");
        Click("交付结果");
        Rc5LocateAndCopyRaw("reopen");
        Click("PrimaryNavigationReferenceColor");DeliveryWaitDarkroom();
    }

    static void Rc5LocateAndCopyRaw(string pass)
    {
        void Invoke(string id)
        {
            var control=SelectionControl(id);ThreadPool.QueueUserWorkItem(_=>
            {try{((InvokePattern)control.GetCurrentPattern(InvokePattern.Pattern)).Invoke();}
             catch(Exception ex) when(ex is ElementNotEnabledException or ElementNotAvailableException){Log("RAW action transient: "+ex.GetType().Name);}});
        }
        Invoke("OnlineVerifyRaw");
        // Verification disables all actions while hashing; do not capture a location button
        // from the previous ready state before that queued command begins.
        Thread.Sleep(500);
        var chosen=SelectionControl("OnlineLocateRaw",e=>
        {
            var parent=TreeWalker.ControlViewWalker.GetParent(e);
            return parent.FindAll(TreeScope.Descendants,Condition.TrueCondition).Cast<AutomationElement>()
                .Any(x=>x.Current.Name.Contains("已按项目") || x.Current.Name.Contains("已核验手动"));
        });
        ThreadPool.QueueUserWorkItem(_=>{try{((InvokePattern)chosen.GetCurrentPattern(InvokePattern.Pattern)).Invoke();}
            catch(Exception ex) when(ex is ElementNotEnabledException or ElementNotAvailableException){Log("RAW location transient: "+ex.GetType().Name);}});
        PickRaw(SourcePath("B"));
        Until(()=>
        {
            try{return Doc(P("runtime/OnlineSelection/workspace.json")).GetProperty("Assets").EnumerateArray()
                .Any(a=>a.TryGetProperty("RawSource",out var id)&&id.ValueKind==JsonValueKind.Object&&id.TryGetProperty("ConfirmedPath",out var located)&&located.GetString()==SourcePath("B"));}
            catch(IOException){return false;}
        },"persisted RAW location",35);
        Invoke("OnlineCopySelectedRaw");Directory.CreateDirectory(P("raw-delivery"));Folder(P("raw-delivery"));
        Until(()=>Directory.GetFiles(P("raw-delivery"),"*.ARW",SearchOption.AllDirectories).Length==1,"one selected RAW copied",60);
        var copies=Directory.GetFiles(P("raw-delivery"),"*.ARW",SearchOption.AllDirectories);
        var source=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(SourcePath("B"))));
        var copied=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(copies.Single())));
        if(source!=copied)throw new InvalidDataException("Copied RAW is not confirmed B");
        Write("raw-copy-"+pass+".json",new {selected="B",count=copies.Length,sha256=copied,sourceUnchanged=true});
        Inventory("raw-ui-"+pass+".json");
        File.WriteAllText(P("capture.txt"),"raw-copy-"+pass);
        Until(()=>File.Exists(P("raw-copy-"+pass+".png")),"rendered RAW copy screenshot",10);
    }

    static void PickRaw(string path)
    {
        nint dialog=0,edit=0,ok=0;
        Until(()=>{dialog=Windows().FirstOrDefault(h=>Cls(h)=="#32770");if(dialog==0)return false;
            EnumChildWindows(dialog,(h,_)=>{if(Cls(h)=="Edit")for(var at=h;at!=0&&at!=dialog;at=GetParent(at))
                if(GetDlgCtrlID(at)==1148){edit=h;break;}if(Cls(h)=="Button"&&GetDlgCtrlID(h)==1)ok=h;return true;},0);
            return edit!=0&&ok!=0;},"owned RAW file picker");
        if(SendMessageTimeout(edit,12,0,path,2,2000,out _)==0)throw new IOException("RAW picker path timeout");
        PostMessage(dialog,0x111,1,ok);Until(()=>!Windows().Contains(dialog),"RAW picker close");
    }
}
