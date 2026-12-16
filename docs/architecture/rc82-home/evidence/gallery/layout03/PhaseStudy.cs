using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using PixelTart.Modules.AssetLibrary;
using RAWSelectionAssistant.Core.Services.Tasks;

internal static class GalleryStudy
{
    static readonly Process Self = Process.GetCurrentProcess();
    static long privatePeak, workingPeak;
    static string rootDir = "", phase = "starting";
    static readonly Stopwatch Clock = Stopwatch.StartNew();

    static long lastLog;
    static long Measure()
    {
        lock (Self)
        {
            Self.Refresh();
            privatePeak = Math.Max(privatePeak, Self.PrivateMemorySize64);
            workingPeak = Math.Max(workingPeak, Self.WorkingSet64);
            if (privatePeak >= 2L * 1024 * 1024 * 1024 || Clock.ElapsedMilliseconds - lastLog > 125)
            {
                lastLog = Clock.ElapsedMilliseconds;
                File.AppendAllText(Path.Combine(rootDir,"peak.tsv"), $"{lastLog}\t{phase}\t{Self.PrivateMemorySize64}\t{Self.WorkingSet64}\t{GC.GetTotalMemory(false)}\t{ThreadPool.ThreadCount}\t{ThreadPool.PendingWorkItemCount}\n");
            }
            if (privatePeak >= 2L * 1024 * 1024 * 1024) Environment.Exit(90);
            return Self.PrivateMemorySize64;
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length != 4 || Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")?.StartsWith("KitaoQA_") != true)
            return 2;
        var root = Path.GetFullPath(args[0]);
        if (!File.Exists(Path.Combine(root, "library.db")) || !File.Exists(Path.Combine(root, "qa-copy"))) return 3;
        rootDir = root;
        string product = Path.GetFullPath(args[1]);
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
        {
            var file = Path.Combine(product, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(file) ? Assembly.LoadFrom(file) : null;
        };
        var guard = new Thread(() =>
        {
            while (true)
            {
                Measure();
                if (Clock.ElapsedMilliseconds >= 180000) Environment.Exit(91);
                Thread.Sleep(20);
            }
        }) { IsBackground = true };
        guard.Start();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        void Fail(Exception ex)
        {
            File.WriteAllText(Path.Combine(root, "failure-local.txt"), ex.ToString());
            app.Shutdown(1);
        }
        app.DispatcherUnhandledException += (_, e) => { e.Handled = true; Fail(e.Exception); };
        app.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                foreach (var item in XDocument.Load(args[2]).Descendants().Attributes("Source"))
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(
                        new Uri("/KitaoPhotoSelector;component/" + item.Value, UriKind.Relative)));
                var result = await RunAsync(root, int.Parse(args[3]));
                await Task.Delay(1500);
                var observation = new { result, afterClose1500msBytes = Measure(), pendingAfterClose = AsyncThumbnail.PendingRequestCount,
                    providerAfterCloseBytes = (AsyncThumbnail.Provider as WpfAssetThumbnailProvider)?.CachedBytes,
                    privatePeak, workingPeak, cpuSeconds = Self.TotalProcessorTime.TotalSeconds };
                File.WriteAllText(Path.Combine(root, "measure.json"), JsonSerializer.Serialize(observation, new JsonSerializerOptions {WriteIndented=true}));
                app.Shutdown(0);
            }
            catch (Exception ex) { Fail(ex); }
        });
        return app.Run();
    }

    static IEnumerable<T> Children<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i=0; i<VisualTreeHelper.GetChildrenCount(parent); ++i)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T hit) yield return hit;
            foreach (var nested in Children<T>(child)) yield return nested;
        }
    }

    static async Task<object> RunAsync(string root, int count)
    {
        long before = Measure();
        var watch = Stopwatch.StartNew();
        phase = "opening";
        double constructStart=watch.Elapsed.TotalMilliseconds;
        var page = new AssetLibraryPage(Path.Combine(root,"library.db"), new TaskOperationBridge(), []);
        var provider = (WpfAssetThumbnailProvider)AsyncThumbnail.GetScopedProvider(page)!;
        double constructed=watch.Elapsed.TotalMilliseconds;
        await page.InitializeForSessionAsync();
        double initialized=watch.Elapsed.TotalMilliseconds;
        var window = new Window { Width = 1600, Height = 900, ShowInTaskbar = false, Content = page };
        phase = "show";
        window.Show();
        double shown=watch.Elapsed.TotalMilliseconds;
        async Task Layout()
        {
            window.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
        await Layout();
        phase = "paging";
        var vm = page.ViewModel;
        if (!vm.IsReady || vm.AssetCards.Count == 0) throw new InvalidDataException("Page not initialized");
        double firstLayoutMs = watch.Elapsed.TotalMilliseconds;
        int firstPage = vm.AssetCards.Count;
        await page.DisposeAsync();window.Content=null;window.Close();
        return new {count,firstPage,firstLayoutMs,constructMs=constructed-constructStart,initializeMs=initialized-constructed,showMs=shown-initialized,layoutIdleMs=firstLayoutMs-shown,concurrentDiagnostic=true};
        /* Original remaining scroll workload omitted for this phase-only diagnostic.
        watch.Restart();
        while (vm.HasMore)
        {
            var n = vm.AssetCards.Count;
            if (!vm.LoadMoreCommand.CanExecute(null)) throw new InvalidDataException("Load more disabled");
            vm.LoadMoreCommand.Execute(null);
            await vm.LoadMoreCommand.ExecutionTask;
            await Layout();
            if (vm.AssetCards.Count <= n) throw new InvalidDataException("Paging stalled");
            calls++;
        }
        int distinctIds = vm.AssetCards.Select(x => x.Asset.AssetId).Distinct().Count();
        var grid = (ListBox)page.FindName("AssetGrid");
        if (grid.Items.Count != count || vm.AssetCards.Count != count || distinctIds != count)
            throw new InvalidDataException($"Expected {count}, got {grid.Items.Count}, {vm.AssetCards.Count}, {distinctIds} distinct");
        double remainingPagesMs = watch.Elapsed.TotalMilliseconds;
        var panel = Children<VirtualizingAssetPanel>(grid).Single();
        var samples = new List<object>();
        var stops = new List<object>();
        long cacheMax = 0;
        double range = panel.ExtentHeight - panel.ViewportHeight;
        if (range <= 0 || panel.ViewportHeight <= 0) throw new InvalidDataException("No scroll range");
        async Task Observe(string label)
        {
            phase = "settle-" + label;
            var wait = Stopwatch.StartNew();
            do { await Task.Delay(25); await Layout(); }
            while (AsyncThumbnail.PendingRequestCount > 0 && wait.ElapsedMilliseconds < 12000);
            double settledMs = wait.Elapsed.TotalMilliseconds;
            var images = Children<Image>(panel).Where(i => !string.IsNullOrEmpty(AsyncThumbnail.GetSourcePath(i))).ToList();
            int ready = images.Count(i=>i.Source is BitmapSource && !AsyncThumbnail.GetHasFailure(i));
            var failed = images.Where(AsyncThumbnail.GetHasFailure).ToList();
            var failedByExtension = failed.GroupBy(i=>Path.GetExtension(AsyncThumbnail.GetSourcePath(i))!.ToLowerInvariant())
                .ToDictionary(g=>g.Key,g=>g.Count());
            stops.Add(new { label, settledMs, thumbnails=images.Count, ready, failed=failed.Count, failedByExtension,
                other=images.Count-ready-failed.Count, pending=AsyncThumbnail.PendingRequestCount, cachedBytes=provider.CachedBytes });
            cacheMax = Math.Max(cacheMax, provider.CachedBytes);
            if (images.Count == 0) throw new InvalidDataException("No thumbnails bound");
        }
        await Observe("start");
        bool tail=false, returned=false;
        int peakRealized=0;
        for (int i=1; i<=80; i++)
        {
            phase = "scroll-" + i;
            double target = range * (40 - Math.Abs(40-i)) / 40;
            watch.Restart();
            panel.SetVerticalOffset(target);
            await Layout();
            double ms = watch.Elapsed.TotalMilliseconds;
            int first = panel.FirstVisibleIndex, last = panel.LastVisibleIndex, realized = panel.RealizedItemCount;
            peakRealized = Math.Max(peakRealized, realized);
            cacheMax = Math.Max(cacheMax, provider.CachedBytes);
            samples.Add(new { step=i, ms, target, actual=panel.VerticalOffset, first, last, realized,
                pending=AsyncThumbnail.PendingRequestCount, cachedBytes=provider.CachedBytes });
            if (i==40) tail = last==count-1;
            if (i==80) returned = first==0;
            if (i%20==0) await Observe(i.ToString());
            if (i==20)
            {
                var bitmap = new RenderTargetBitmap((int)page.ActualWidth, (int)page.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(page);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var output = File.Create(Path.Combine(root,"page.png"));
                encoder.Save(output);
            }
        }
        phase = "closing";
        var beforeClose = Measure();
        var budget = provider.MemoryBudgetBytes;
        watch.Restart();
        await page.DisposeAsync();
        window.Content = null;
        window.Close();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        double closeMs = watch.Elapsed.TotalMilliseconds;
        return new {count, before, firstPage, firstLayoutMs, remainingPagesMs, calls, distinctIds, range, peakRealized,
            tail, returned, budget, cacheMax, beforeClose, closeMs, pendingAtClose=AsyncThumbnail.PendingRequestCount,
            failureEvents=AsyncThumbnail.FailureCount, stops, samples}; */
    }
}
