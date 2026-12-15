using System.IO;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.OnlineSelection;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class Rc8SelectionSourceLeaseTests
{
    [TestMethod]
    public Task ProxyRenderingDeniesConcurrentSourceReplacement() => RunSta(async () =>
    {
        var root=Path.Combine(Path.GetTempPath(),"RC8-source-lease-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try
        {
            var source=Path.Combine(root,"source.jpg");await File.WriteAllBytesAsync(source,[255,216,255,217]);
            var renderer=new ReplacementRenderer(source);var store=new InMemorySelectionWorkspaceStore();
            var vm=new OnlineSelectionViewModel(store:store,proxyService:new SelectionProxyJpegService(renderer),proxyRootDirectory:Path.Combine(root,"proxies"));
            vm.ProjectName="送选来源锁测试";vm.ClientName="测试客户";vm.TargetCountText="1";
            var result=await vm.CreateForWorkflowAsync([source],Guid.NewGuid());Assert.IsTrue(result.Succeeded);
            Assert.IsTrue(renderer.ReplaceDenied);Assert.AreEqual(4,new FileInfo(source).Length);
            Assert.IsNotNull((await store.LoadAsync()).Assets.Single().SourceContentSha256);
        }
        finally {Directory.Delete(root,true);}
    });
    private sealed class ReplacementRenderer(string source):ISelectionProxyRenderer
    {
        public string Name=>"Owned replacement probe";public bool ReplaceDenied{get;private set;}
        public async Task RenderJpegAsync(string path,Stream destination,SelectionProxyOptions options,CancellationToken ct=default)
        {
            try{await File.WriteAllTextAsync(source,"replacement",ct);}catch(IOException){ReplaceDenied=true;}
            await destination.WriteAsync(new byte[]{255,216,255,217},ct);
        }
    }
}
