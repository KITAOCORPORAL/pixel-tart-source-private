using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Runs only in the isolated QA invocation. No commands or changes to the visual tree.
public static class StartupHook
{
    static IEnumerable<DependencyObject> Visuals(DependencyObject parent)
    {
        yield return parent;
        for (int i=0; i<VisualTreeHelper.GetChildrenCount(parent); i++)
            foreach(var child in Visuals(VisualTreeHelper.GetChild(parent,i))) yield return child;
    }

    public static void Initialize()
    {
        var root = Environment.GetEnvironmentVariable("ARCH_CAPTURE_ROOT");
        if (root == null || Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME") != "1" ||
            Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT") != Path.Combine(root,"runtime") ||
            Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")?.StartsWith("KitaoQA_") != true) return;
        new Thread(() =>
        {
            while (Application.Current == null) Thread.Sleep(40);
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(160) };
                timer.Tick += (_,_) =>
                {
                    var request = Path.Combine(root,"capture.txt");
                    if (!File.Exists(request) || Application.Current?.MainWindow is not { IsVisible: true } window) return;
                    try
                    {
                        var tag = File.ReadAllText(request);
                        if (tag.Length is 0 or > 64 || tag.Any(c=>!char.IsAsciiLetterOrDigit(c) && c!='-')) return;
                        var file = Path.Combine(root,tag+".png");
                        if (File.Exists(file) || window.ActualWidth<400 || window.ActualHeight<300) return;
                        if(tag=="07d-library")
                        {
                            var library=Visuals(window).OfType<FrameworkElement>().FirstOrDefault(f=>f.IsVisible && f.GetType().FullName=="PixelTart.Modules.AssetLibrary.AssetLibraryPage");
                            if(library is null) return;
                            var vm=library.DataContext;
                            if (vm==null) return;
                            var cards=((System.Collections.IEnumerable)vm.GetType().GetProperty("AssetCards")!.GetValue(vm)!).Cast<object>().ToList();
                            if(cards.Count!=1 || vm.GetType().GetProperty("IsLoading")!.GetValue(vm) is not false) return;
                            var asset=cards[0].GetType().GetProperty("Asset")!.GetValue(cards[0])!;
                            if(asset.GetType().GetProperty("DisplayName")!.GetValue(asset)?.ToString()!="ARCH_0002.jpg")return;
                            var systems=((System.Collections.IEnumerable)vm.GetType().GetProperty("SystemCollections")!.GetValue(vm)!).Cast<object>().First();
                            if(!Equals(systems.GetType().GetProperty("Count")!.GetValue(systems),1))return;
                            var observed=new {count=cards.Count,allAssetsCount=1,assetId=asset.GetType().GetProperty("AssetId")!.GetValue(asset),name="ARCH_0002.jpg"};
                            File.WriteAllText(Path.Combine(root,"library-visible.json"),System.Text.Json.JsonSerializer.Serialize(observed));
                        }
                        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                        bitmap.Render(window);
                        var encoder = new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using(var stream=new FileStream(file+".tmp",FileMode.CreateNew,FileAccess.Write,FileShare.None)) encoder.Save(stream);
                        File.Move(file+".tmp",file);
                    }
                    catch(IOException) { /* request can still be in the process of being written */ }
                    catch(Exception error) { timer.Stop();File.WriteAllText(Path.Combine(root,"capture-error.txt"),error.GetType().Name); }
                };
                timer.Start();
            }));
        }) { IsBackground = true }.Start();
    }
}
