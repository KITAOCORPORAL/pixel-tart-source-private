using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

// Only observes existing WPF drawings, focus, key events and pane state. All input is sent through the ordinary window.
public static class StartupHook
{
    public static void Initialize()
    {
        if (Environment.GetEnvironmentVariable("KITAO_SPLIT_OBSERVATION") is not { Length: > 0 } root) return;
        new Thread(() =>
        {
            while (Application.Current is null) Thread.Sleep(20);
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => Start(root));
        }) { IsBackground = true }.Start();
    }

    static IEnumerable<FrameworkElement> Named(DependencyObject? element,string name)
    {
        if (element is null) yield break;
        if (element is FrameworkElement f && f.Name == name && f.IsVisible) yield return f;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            foreach (var child in Named(VisualTreeHelper.GetChild(element,i),name)) yield return child;
    }

    static void Start(string root)
    {
        string? done = null, last = null; var windows = new HashSet<Window>();
        void Record(string line)
        {
            if (line == last) return;
            last = line; File.AppendAllText(Path.Combine(root,"observer.log"),line + Environment.NewLine);
        }
        var timer = new DispatcherTimer(DispatcherPriority.Normal){ Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_,_) => {
            try
            {
                foreach (Window window in Application.Current.Windows)
                    if (windows.Add(window))
                    {
                        void Key(string direction, KeyEventArgs e) => Record($"{direction} {e.Key}/{e.SystemKey} focused={Keyboard.FocusedElement?.GetType().Name}");
                        window.AddHandler(Keyboard.PreviewKeyDownEvent,new KeyEventHandler((_,e)=>Key("down",e)),true);
                        window.AddHandler(Keyboard.PreviewKeyUpEvent,new KeyEventHandler((_,e)=>Key("up",e)),true);
                        window.Deactivated += (_,_) => Record("deactivated " + window.GetType().Name);
                    }
                string request = Path.Combine(root,"snap-request.txt");
                if (!File.Exists(request)) return;
                string key = File.ReadAllText(request).Trim();
                if (key == done || !key.StartsWith("texture-after-") || !key.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')) return;
                var views = Application.Current.Windows.Cast<Window>().SelectMany(w => Named(w,"PhotoViewport")).ToArray();
                foreach (var view in views)
                {
                    var drawing = VisualTreeHelper.GetDrawing(view);
                    if (drawing is null || CompositionCapture.PhotoRectangle(drawing,new Rect(view.RenderSize)).visible.IsEmpty) continue;
                    var target = view.DataContext.GetType().GetProperty("ActiveTarget")?.GetValue(view.DataContext);
                    var path = target?.GetType().GetProperty("Path")?.GetValue(target) as string;
                    if (!string.Equals(path,Path.Combine(root,"sources","B","candlelight.jpg"),StringComparison.OrdinalIgnoreCase)) continue;
                    var owner = Window.GetWindow(view)!;
                    var legend = Named(owner,"ClippingHint").OfType<TextBlock>().FirstOrDefault()?.Text;
                    bool warning = legend?.StartsWith("sRGB 输出裁切 ·") == true;
                    if (warning != key.StartsWith("texture-after-warning")) continue;
                    Directory.CreateDirectory(Path.Combine(root,"composition"));
                    var capture = CompositionCapture.Capture(drawing,view.RenderSize,Path.Combine(root,"composition",key+".png"));
                    var output = Path.Combine(root,"snap-"+key+".json");
                    File.WriteAllText(output+".tmp",JsonSerializer.Serialize(new{targetPath=path,warning,legend,windowActive=owner.IsActive,composition=new{darkroom=capture}}));
                    File.Move(output+".tmp",output); done=key; return;
                }
                Record(key+" views="+views.Length+" "+string.Join(", ",views.Select(v=>$"{v.ActualWidth:F0}x{v.ActualHeight:F0} {v.GetType().GetProperty("Mode")?.GetValue(v)} drawing={VisualTreeHelper.GetDrawing(v)?.Bounds}")));
            }
            catch (Exception e) { Record(e.GetType().Name+" "+e.Message); }
        };
        timer.Start();
    }
}
