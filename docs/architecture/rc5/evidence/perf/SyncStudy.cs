using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;

// Exercise the exact adjustment merge called by PhotoGradeSyncStepCommand.
// Targets are detached to separate recipe cost from filmstrip layout, IO and previews.
internal static class SyncStudy
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length != 2 || Directory.Exists(args[0])) return 2;
        var root = Directory.CreateDirectory(args[0]).FullName;
        Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME", "1");
        Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT", Path.Combine(root,"runtime"));
        var process = Process.GetCurrentProcess();
        long privatePeak = 0, workingPeak = 0;
        var stop = false;
        var guard = new Thread(() => {
            while (!Volatile.Read(ref stop)) {
                process.Refresh();
                privatePeak = Math.Max(privatePeak, process.PrivateMemorySize64);
                workingPeak = Math.Max(workingPeak, process.WorkingSet64);
                if (privatePeak > 1900L * 1024 * 1024) Environment.Exit(90);
                Thread.Sleep(10);
            }
        }) { IsBackground = true };
        guard.Start();
        try
        {
            var rows = new List<object>();
            foreach (var size in new[]{100,500,1000,5000})
            {
                var dir = Path.Combine(args[1],size.ToString(),"photos");
                var paths = Directory.GetFiles(dir,"*.jpg").Order().ToArray();
                if (paths.Length != size) throw new InvalidDataException("Fixture count differs");
                using var vm = new ReferenceColorWorkspaceViewModel(new NoDialogs());
                var targets = paths.Select((p,i) => new ReferenceTargetItem(p) { Rating=i%6, ColorLabel="绿", IsSelected=true }).ToArray();
                var nodeId=Guid.NewGuid();var selected=new HashSet<Guid>{nodeId};
                var times=new List<double>();long allocations=0;double cpu=0;var gc=new int[3];
                for(int pass=0;pass<9;pass++)
                {
                    var ev=pass%2==0?.75:-.5;
                    var stack=new ColorAdjustmentStack([new(nodeId,ColorStudioNodeType.BasicTone,"Exposure",NumericParameters:new Dictionary<string,double>{{"exposure",ev}})]);
                    var before=GC.GetTotalAllocatedBytes();var ticks=process.TotalProcessorTime;
                    for(int i=0;i<3;i++)gc[i]-=GC.CollectionCount(i);
                    var started=Stopwatch.GetTimestamp();
                    vm.SyncSelectedColorNodes(stack,selected,targets);
                    times.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                    for(int i=0;i<3;i++)gc[i]+=GC.CollectionCount(i);
                    cpu+=(process.TotalProcessorTime-ticks).TotalMilliseconds;allocations+=GC.GetTotalAllocatedBytes()-before;
                    for(int i=0;i<targets.Length;i++)
                    {
                        var t=targets[i];var node=t.ColorAdjustmentStackSnapshot?.Nodes.Single();
                        if(node?.Id!=nodeId||node.NumericParameters["exposure"]!=ev||t.Rating!=i%6||t.ColorLabel!="绿"||!t.IsSelected||t.Path!=paths[i])
                            throw new InvalidDataException("Adjustment or metadata differs");
                    }
                }
                var sorted=times.Order().ToArray();
                rows.Add(new{size,samplesMs=times,p50Ms=sorted[4],p95Ms=sorted[8],cpuMs=cpu,allocatedBytes=allocations,gcCollections=gc,verifiedItems=9*size});
                Console.WriteLine($"{size} targets: {sorted[4]:F3}/{sorted[8]:F3} ms");
            }
            Volatile.Write(ref stop,true);guard.Join();
            var report = new {scope="Published desktop VM SyncSelectedColorNodes on detached JPEG targets. One synthetic content, no decode, UI, file save, real RAW, preview or rendering. Nine changes including initial application. Timing excludes verification.",
                desktopSha256=Hash(typeof(ReferenceColorWorkspaceViewModel).Assembly.Location),coreSha256=Hash(typeof(ColorAdjustmentStack).Assembly.Location),rows,privatePeakBytes=privatePeak,workingSetPeakBytes=workingPeak,limitBytes=2L*1024*1024*1024};
            File.WriteAllText(Path.Combine(root,"RESULT.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
            return 0;
        }
        catch(Exception e){File.WriteAllText(Path.Combine(root,"private-error.log"),e.ToString());return 1;}
        finally { Volatile.Write(ref stop,true);guard.Join(); }
    }
    static string Hash(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();}
    sealed class NoDialogs : IDialogService
    {
        static Exception Unexpected() => new InvalidOperationException("Unexpected dialog");
        public string? ChooseFolder(string t,string? path=null)=>throw Unexpected();
        public IReadOnlyList<string> ChooseFiles(string t,string f,bool m=true)=>throw Unexpected();
        public string? ChooseSaveFile(string t,string f,string x,string? hint=null)=>throw Unexpected();
        public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> ids)=>throw Unexpected();
        public void ShowInfo(string message)=>throw Unexpected();
        public void ShowError(string message)=>throw Unexpected();
        public bool Confirm(string m,string t)=>throw Unexpected();
        public HelpAction ShowHelp()=>throw Unexpected();
        public void ShowFeedback()=>throw Unexpected();
        public RawFileEntry? ChooseRawCandidate(IReadOnlyList<RawFileEntry> c)=>throw Unexpected();
        public bool ShowMediaDetails(MediaSelectionItem item,bool advanced)=>throw Unexpected();
        public void RevealFile(string path)=>throw Unexpected();
    }
}
