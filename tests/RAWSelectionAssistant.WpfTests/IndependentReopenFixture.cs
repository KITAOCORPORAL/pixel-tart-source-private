using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Xml.Linq;

namespace RAWSelectionAssistant.WpfTests;

// A full VSTest run can share a host and shuffle tests. Always prove that the writer and
// reader are different processes. Never edit a stored PID or consume a different project.
internal static class IndependentReopenFixture
{
    public static string Root(string key) => Environment.GetEnvironmentVariable(key)
        ?? Directory.CreateTempSubdirectory("gj-reopen-").FullName;

    public static async Task<string> Prepare<T>(string key,string receipt,string producer)
    {
        var root=Root(key);
        var existing=Path.Combine(root,receipt);
        if (File.Exists(existing))
        {
            using var json=JsonDocument.Parse(await File.ReadAllTextAsync(existing));
            if (json.RootElement.GetProperty("pid").GetInt32()!=Environment.ProcessId) return root;
        }
        // A second testhost writes the fixture in a separate workspace. Keep the original
        // same-host evidence untouched and run the original reopen assertions in this host.
        var isolated=Directory.CreateDirectory(Path.Combine(root,"writer-"+Guid.NewGuid().ToString("N"))).FullName;
        var host=Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
        if (string.IsNullOrEmpty(host)) host=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"dotnet","dotnet.exe");
        var start=new ProcessStartInfo(host){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=isolated,
            RedirectStandardOutput=true,RedirectStandardError=true};
        start.Environment[key]=isolated;
        start.Environment["PIXEL_TART_ISOLATED_RUNTIME"]="1";
        start.Environment["PIXEL_TART_ISOLATED_RUNTIME_ROOT"]=Path.Combine(isolated,"runtime");
        start.Environment["TEMP"]=start.Environment["TMP"]=Directory.CreateDirectory(Path.Combine(isolated,"temp")).FullName;
        start.Environment["LOCALAPPDATA"]=Directory.CreateDirectory(Path.Combine(isolated,"local")).FullName;
        foreach(var arg in new[]{"vstest",typeof(T).Assembly.Location,"/TestCaseFilter:FullyQualifiedName="+typeof(T).FullName+"."+producer,
            "/Logger:trx;LogFileName=writer.trx","/ResultsDirectory:"+isolated})start.ArgumentList.Add(arg);
        using var child=Process.Start(start)??throw new InvalidOperationException("Unable to start independent test writer");
        var stdout=child.StandardOutput.ReadToEndAsync();var stderr=child.StandardError.ReadToEndAsync();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(110));
        try {await child.WaitForExitAsync(timeout.Token);}
        catch(OperationCanceledException){if(!child.HasExited)child.Kill(entireProcessTree:true);throw;}
        await File.WriteAllTextAsync(Path.Combine(isolated,"writer.log"),(await stdout)+(await stderr));
        Assert.AreEqual(0,child.ExitCode,producer+" failed. Inspect the isolated writer log.");
        var doc=XDocument.Load(Path.Combine(isolated,"writer.trx"));
        var row=doc.Descendants().Single(e=>e.Name.LocalName=="UnitTestResult");
        Assert.AreEqual(producer,(string?)row.Attribute("testName"));
        Assert.AreEqual("Passed",(string?)row.Attribute("outcome"));
        Assert.IsTrue(File.Exists(Path.Combine(isolated,receipt)),"Missing independent producer receipt");
        return isolated;
    }
}
