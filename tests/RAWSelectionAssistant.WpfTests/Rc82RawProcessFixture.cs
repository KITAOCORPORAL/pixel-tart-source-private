using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace RAWSelectionAssistant.WpfTests;

// Full RAW and explicit complete-App cases use this boundary. Their original methods run
// unchanged in one independent testhost each; the outer runner still guards descendants.
internal static class Rc82RawProcessFixture
{
    private const string ChildKey="KITAO_RC82_HEAVY_CHILD";
    [DllImport("user32")] private static extern nint GetThreadDesktop(uint id);
    [DllImport("kernel32")] private static extern uint GetCurrentThreadId();
    [DllImport("user32",CharSet=CharSet.Unicode)] private static extern bool GetUserObjectInformation(nint handle,int index,StringBuilder buffer,int length,out int used);
    [DllImport("user32",EntryPoint="GetUserObjectInformationW",ExactSpelling=true)] private static extern bool GetDesktopFlag(nint handle,int index,out int value,int length,out int used);

    public static async Task Run<T>(string method,Func<Task> original)
    {
        if(!await RunIfParent<T>(method))await original();
    }

    public static async Task<bool> RunIfParent<T>(string method,string? sharedWorkspace=null,IReadOnlyDictionary<string,string>? outputs=null)
    {
        var identity=typeof(T).FullName+"."+method;
        if(Environment.GetEnvironmentVariable(ChildKey)==identity)return false;
        if(Environment.GetEnvironmentVariable(ChildKey) is not null)throw new InvalidOperationException("Nested heavy test isolation is not supported.");
        var desktop=GetThreadDesktop(GetCurrentThreadId());var name=new StringBuilder(256);
        if(!GetUserObjectInformation(desktop,2,name,512,out _)||
            name.ToString()!=Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")||
            !name.ToString().StartsWith("KitaoQA_",StringComparison.Ordinal)||
            !GetDesktopFlag(desktop,6,out var input,4,out _)||input!=0)
            throw new InvalidOperationException("Heavy RAW validation requires the original owned non-input desktop.");
        if(Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME")!="1"||
            Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT") is not {Length:>0} runtime)
            throw new InvalidOperationException("An explicit isolated runtime is required.");
        var root=Directory.CreateDirectory(Path.Combine(runtime,"heavy-tests",typeof(T).Name+"-"+method+"-"+Guid.NewGuid().ToString("N"))).FullName;
        var host=Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
        if(string.IsNullOrEmpty(host))host=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"dotnet","dotnet.exe");
        var start=new ProcessStartInfo(host){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=root,RedirectStandardOutput=true,RedirectStandardError=true};
        start.Environment[ChildKey]=identity;
        start.Environment["PIXEL_TART_ISOLATED_RUNTIME_ROOT"]=Directory.CreateDirectory(Path.Combine(sharedWorkspace??root,"runtime")).FullName;
        start.Environment["TEMP"]=start.Environment["TMP"]=Directory.CreateDirectory(Path.Combine(root,"temp")).FullName;
        start.Environment["LOCALAPPDATA"]=Directory.CreateDirectory(Path.Combine(sharedWorkspace??root,"local")).FullName;
        if(outputs is not null)foreach(var pair in outputs)start.Environment[pair.Key]=pair.Value;
        // All authorized input and explicit output variables are inherited, including
        // their existing missing-input behavior. No alternative RAW or CMS root is added.
        foreach(var argument in new[]{"vstest",typeof(T).Assembly.Location,"/TestCaseFilter:FullyQualifiedName="+identity,
            "/Logger:trx;LogFileName=child.trx","/Logger:console;verbosity=detailed","/ResultsDirectory:"+root})start.ArgumentList.Add(argument);
        using var child=Process.Start(start)??throw new InvalidOperationException("Independent RAW testhost did not start.");
        var created=child.StartTime.ToUniversalTime();var stdout=child.StandardOutput.ReadToEndAsync();var stderr=child.StandardError.ReadToEndAsync();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(180));
        try{await child.WaitForExitAsync(timeout.Token);}
        catch(OperationCanceledException)
        {
            if(!child.HasExited)child.Kill(entireProcessTree:true);
            await child.WaitForExitAsync();
            await File.WriteAllTextAsync(Path.Combine(root,"child.log"),(await stdout)+(await stderr));
            Assert.Fail("Independent RAW test timed out after 180 seconds; original outputs and child log retained.");
        }
        await File.WriteAllTextAsync(Path.Combine(root,"child.log"),(await stdout)+(await stderr));
        var trx=Path.Combine(root,"child.trx");Assert.IsTrue(File.Exists(trx),"Independent RAW test did not publish TRX; exit="+child.ExitCode);
        var document=XDocument.Load(trx);var rows=document.Descendants().Where(e=>e.Name.LocalName=="UnitTestResult").ToArray();
        Assert.HasCount(1,rows,"Exact method filter must produce exactly one result.");
        var row=rows.Single();Assert.AreEqual(method,(string?)row.Attribute("testName"));
        var definition=document.Descendants().Single(e=>e.Name.LocalName=="TestMethod");
        Assert.AreEqual(typeof(T).FullName,(string?)definition.Attribute("className"));Assert.AreEqual(method,(string?)definition.Attribute("name"));
        var outcome=(string?)row.Attribute("outcome");
        await File.WriteAllTextAsync(Path.Combine(root,"isolation.json"),JsonSerializer.Serialize(new{method=identity,parentPid=Environment.ProcessId,childPid=child.Id,childCreatedUtc=created,exitCode=child.ExitCode,outcome,sameOwnedNonInputDesktop=true,originalMethod=true,originalInputEnvironment=true}));
        if(outcome=="NotExecuted")Assert.Inconclusive("Independent original RAW test was not executed: "+row.Descendants().FirstOrDefault(e=>e.Name.LocalName=="Message")?.Value);
        Assert.AreEqual("Passed",outcome,"Independent original RAW assertions failed; inspect retained child.trx and child.log.");
        Assert.AreEqual(0,child.ExitCode,"Independent RAW process exit must agree with Passed.");
        return true;
    }
}
