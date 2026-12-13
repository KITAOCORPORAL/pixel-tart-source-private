using System.IO;
using System.Diagnostics;
using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.OnlineSelection;
using RAWSelectionAssistant.ViewModels;

// Only the public operation on the actual desktop assembly is timed. No disk or network.
var rows = new List<object>();
foreach (int n in new[] { 50, 500, 2000, 5000 })
{
    var page = new OnlineSelectionProjectViewModel(new NoneOnlineSelectionProvider(),
        new InMemorySelectionWorkspaceStore(), new SelectionResultSyncService(new FileNameNormalizer()));
    var p = SelectionProjectFactory.CreateDraft("audit", "local", 20);
    var t = DateTimeOffset.UtcNow;
    var ids = new Random(1213);
    Guid NewId() { var b = new byte[16]; ids.NextBytes(b); return new Guid(b); }
    var photos = Enumerable.Range(0,n).Select(i => new SelectionAsset(NewId(),p.Id,"FRAME.JPG","",null,
        SelectionAssetStatus.Ready,i,false,t,t)).ToArray();
    var choices = photos.Select((a,i)=>new SelectionFinalItem(p.Id,a.Id,a.OriginalFileName,i%2==0,i%3==0,i.ToString(),false)).Reverse().ToArray();
    var locked = new SelectionFinalResult(p.Id,t,choices){Revision=5,IsLocked=true};
    await page.OpenProjectAsync(p,assets:photos);
    var samples = new List<double>(); var allocation = new List<long>();
    for (int j=-2;j<9;j++)
    {
        var start=Stopwatch.GetTimestamp();var initial=GC.GetAllocatedBytesForCurrentThread();
        page.ApplyFinalResult(locked);
        var bytes=GC.GetAllocatedBytesForCurrentThread()-initial;var elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if(j>=0){samples.Add(elapsed);allocation.Add(bytes);}
        if(page.Assets.Count!=n || page.Assets.Where((a,i)=> a.Id!=photos[i].Id || a.CustomerNote!=i.ToString() ||
            a.IsFavorite!=(i%3==0) || a.IsSelected!=(i%2==0)).Any()) throw new InvalidDataException();
    }
    rows.Add(new { n, samples, medianMs=samples.Order().ElementAt(4), medianAllocatedBytes=allocation.Order().ElementAt(4) });
}
Console.WriteLine(JsonSerializer.Serialize(new{version=FileVersionInfo.GetVersionInfo(typeof(OnlineSelectionProjectViewModel).Assembly.Location).ProductVersion,rows},new JsonSerializerOptions{WriteIndented=true}));
