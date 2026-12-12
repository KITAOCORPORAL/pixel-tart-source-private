using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Read one retained WPF drawing per requested checkpoint. The observer never
// calls an editor or input method, saves a frame, or converts a full-size image.
public static class StartupHook
{
    public static void Initialize()
    {
        var root = Environment.GetEnvironmentVariable("KITAO_SPLIT_OBSERVATION");
        if (string.IsNullOrEmpty(root)) return;
        RawMemoryCapture.Start(root);
        File.WriteAllText(Path.Combine(root,"observer-started.txt"),Environment.ProcessId.ToString());
        new Thread(() =>
        {
            while (Application.Current == null) Thread.Sleep(20);
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => Monitor(root)));
        }) { IsBackground = true }.Start();
    }

    static FrameworkElement? Find(DependencyObject? element)
    {
        if (element == null) return null;
        if (element is FrameworkElement { Name: "PhotoViewport", IsVisible: true } view) return view;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            if (Find(VisualTreeHelper.GetChild(element, i)) is { } result) return result;
        return null;
    }
    static object? Prop(object o, string key) => o.GetType().GetProperty(key)?.GetValue(o);
    static double[] Box(Rect rect) => [rect.Left, rect.Top, rect.Width, rect.Height];
    static readonly double[][] Probes = [[.19,.33],[.27,.53],[.37,.67],[.63,.37],[.74,.51],[.83,.64]];

    static int[] Color(BitmapSource bmp, double x, double y)
    {
        var pixel = new Int32Rect(Math.Clamp((int)(x * bmp.PixelWidth), 0, bmp.PixelWidth - 1), Math.Clamp((int)(y * bmp.PixelHeight), 0, bmp.PixelHeight - 1), 1, 1);
        var tiny = new CroppedBitmap(bmp, pixel);
        var rgb = new FormatConvertedBitmap(tiny, PixelFormats.Rgb24, null, 0);
        var bytes = new byte[3]; rgb.CopyPixels(bytes, 3, 0);
        return bytes.Select(b => (int)b).ToArray();
    }
    static void Inspect(Drawing drawing, Rect clip, Point[] points, int[]?[] colors, List<double> lines)
    {
        if (drawing is DrawingGroup group)
        {
            if (group.Transform != null && !group.Transform.Value.IsIdentity) throw new InvalidDataException("Unmapped drawing transform");
            if (group.ClipGeometry != null) clip.Intersect(group.ClipGeometry.Bounds);
            foreach (var child in group.Children) Inspect(child, clip, points, colors, lines);
        }
        if (drawing is GeometryDrawing { Geometry: LineGeometry line } && Math.Abs(line.StartPoint.X-line.EndPoint.X)<.001)
            lines.Add(line.StartPoint.X);
        if (drawing is not ImageDrawing { ImageSource: BitmapSource bmp } image) return;
        for (int i=0; i<points.Length; i++)
            if (clip.Contains(points[i]) && image.Rect.Contains(points[i]))
                colors[i] = Color(bmp, (points[i].X-image.Rect.Left)/image.Rect.Width, (points[i].Y-image.Rect.Top)/image.Rect.Height);
    }
    static object? Snapshot(string root, string key)
    {
        var view = Find(Application.Current.MainWindow);
        if (view == null || VisualTreeHelper.GetDrawing(view) is not { } drawing) return null;
        var original=Prop(view,"Original") as BitmapSource; var matched=Prop(view,"Matched") as BitmapSource;
        if(original==null && matched==null) return null;
        var state=Prop(view,"State")!;
        double width=view.ActualWidth, height=view.ActualHeight;
        var viewport = new Rect(view.RenderSize);
        var normalizedProbes = Probes;
        if (CompositionCapture.Enabled)
        {
            // A portrait leaves substantial letterboxing. Keep the probes on the photograph.
            var actual = CompositionCapture.PhotoRectangle(drawing, viewport).visible;
            if (actual.IsEmpty || actual.Width < 1 || actual.Height < 1) return null;
            normalizedProbes = Probes.Select(p => new[] { (actual.Left+p[0]*actual.Width)/width,
                (actual.Top+p[1]*actual.Height)/height }).ToArray();
        }
        var points=normalizedProbes.Select(p=>new Point(p[0]*width,p[1]*height)).ToArray();
        var colors=new int[]?[points.Length]; var lines=new List<double>();
        Inspect(drawing,new Rect(view.RenderSize),points,colors,lines);
        if(!colors.Any(p=>p is not null)) return null;
        var corner=view.PointToScreen(new Point(0,0));var end=view.PointToScreen(new Point(width,height));
        var size=(Size)Prop(state,"ImageSize")!;
        var active = Prop(view.DataContext, "ActiveTarget");
        if (active == null) return null;
        var targetPath = Prop(active, "Path") as string;
        if (targetPath == null) return null;
        var composition = CompositionCapture.Save(root, key, view, drawing, active, targetPath);
        if (CompositionCapture.Requested(key) && composition == null) return null;
        return new {mode=Prop(view,"Mode"), split=Prop(view,"Split"),width,height,screen=Box(new Rect(corner,end)),
            captured=view.IsMouseCaptured,zoom=Prop(state,"Zoom"),fit=Prop(state,"IsFit"),panX=Prop(state,"PanX"),panY=Prop(state,"PanY"),
            viewSourceSize=new[]{size.Width,size.Height},originalSize=new[]{original?.PixelWidth,original?.PixelHeight},matchedSize=new[]{matched?.PixelWidth,matched?.PixelHeight},targetPath,
            verticalLineDip=lines,normalizedProbes,rgb=colors,composition};
    }
    static void Monitor(string root)
    {
        SelectionObserver.Start(root);
        string? last=null;
        var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(80)};
        timer.Tick+=(_,_)=>{
            var request=Path.Combine(root,"snap-request.txt");
            try {
                if(!File.Exists(request)) return;
                using var stream=new FileStream(request,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                using var reader=new StreamReader(stream);string key=reader.ReadToEnd().Trim();
                if(key==last || key.Length==0 || !key.All(c=>char.IsAsciiLetterOrDigit(c)||c=='-')) return;
                var target=Path.Combine(root,"snap-"+key+".json");
                if(File.Exists(target)) { last=key; return; }
                var snapshot=Snapshot(root,key);if(snapshot==null) return;
                File.WriteAllText(target+".tmp",JsonSerializer.Serialize(snapshot));File.Move(target+".tmp",target,false);last=key;
            } catch(IOException) { } catch(Exception e) {File.WriteAllText(Path.Combine(root,"snap-error.txt"),e.GetType().Name+" "+e.Message);}
        };
        timer.Start();
    }
}
