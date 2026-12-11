using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Render the existing WPF display list at the visible size. No source decode, edit or full-size copy.
internal static class CompositionCapture
{
    internal static readonly bool Enabled = Environment.GetEnvironmentVariable("SONY_COMPOSITION") == "1";
    internal static bool Requested(string key) => Enabled &&
        (key.StartsWith("composition-", StringComparison.Ordinal) || key.StartsWith("texture-after", StringComparison.Ordinal));

    internal static (Rect whole, Rect visible) PhotoRectangle(Drawing drawing, Rect viewport)
    {
        Rect whole = Rect.Empty, visible = Rect.Empty;
        void Visit(Drawing node, Rect clip)
        {
            if (node is DrawingGroup group)
            {
                if (group.Transform is not null && !group.Transform.Value.IsIdentity)
                    throw new InvalidDataException("Unmapped retained drawing transform");
                if (group.ClipGeometry != null) clip.Intersect(group.ClipGeometry.Bounds);
                foreach (var child in group.Children) Visit(child, clip);
            }
            else if (node is ImageDrawing image)
            {
                whole.Union(image.Rect);
                visible.Union(Rect.Intersect(image.Rect, clip));
            }
        }
        Visit(drawing, viewport);
        return (whole, visible);
    }

    static T? Find<T>(DependencyObject root, Predicate<T> match) where T : FrameworkElement
    {
        if (root is T element && element.IsVisible && match(element)) return element;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (Find(VisualTreeHelper.GetChild(root, i), match) is { } child) return child;
        return null;
    }

    static void WritePng(BitmapSource pixels, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(pixels));
        using var output = File.Create(path);
        encoder.Save(output);
    }

    static double[] Box(Rect rect) => [rect.Left, rect.Top, rect.Width, rect.Height];

    internal static object Capture(Drawing drawing, Size elementSize, string path)
    {
        var (whole, visible) = PhotoRectangle(drawing, new Rect(elementSize));
        if (visible.IsEmpty || visible.Width < 1 || visible.Height < 1)
            throw new InvalidDataException("The requested photo is not visible");
        // Pixel centres follow the real DIP raster at 96 dpi. Retain up to one pixel of
        // antialiased boundary in the crop and record the subpixel origin for readback.
        int left = (int)Math.Floor(visible.Left), top = (int)Math.Floor(visible.Top);
        int width = (int)Math.Ceiling(visible.Right)-left, height = (int)Math.Ceiling(visible.Bottom)-top;
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.PushTransform(new TranslateTransform(-left, -top));
            context.DrawDrawing(drawing);
            context.Pop();
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        WritePng(bitmap, path);
        return new { file = Path.GetFileName(path), elementDip = new[]{elementSize.Width, elementSize.Height},
            fullPhotoDip = Box(whole), visiblePhotoDip = Box(visible), rasterOriginDip = new[]{left,top},
            pixelSize = new[]{width,height} };
    }

    internal static object? Save(string root, string key, FrameworkElement view, Drawing drawing, object active, string path)
    {
        if (!Requested(key)) return null;
        var label = Path.GetFileName(Path.GetDirectoryName(path));
        if (label is not ("A" or "B") ||
            key.StartsWith("composition-", StringComparison.Ordinal) && !key.StartsWith("composition-"+label+"-", StringComparison.Ordinal) ||
            key.StartsWith("texture-after", StringComparison.Ordinal) && label != "B")
            throw new InvalidOperationException("The requested photo observation does not match the active RAW.");
        var directory = Directory.CreateDirectory(Path.Combine(root, "composition")).FullName;
        string FileFor(string role) => Path.Combine(directory, key+"-"+role+".png");
        var strip = Find<ListBox>(Application.Current.MainWindow, item => item.Name == "PhotoStrip");
        Image? thumbnail = null;
        Drawing? thumbDrawing = null;
        string stripResult = "PhotoStrip was not found.";
        if (strip is not null)
        {
            thumbnail = Find<Image>(strip, image => ReferenceEquals(active, image.DataContext));
            if (thumbnail is null) stripResult = "The active PhotoStrip item has no visible Image control.";
            else if (thumbnail.Source is not BitmapSource)
                stripResult = "The active PhotoStrip Image control has no bitmap source.";
            else if (VisualTreeHelper.GetDrawing(thumbnail) is not { } retained)
                stripResult = "The active PhotoStrip image has no retained drawing.";
            else
            {
                thumbDrawing = retained;
                stripResult = "Captured.";
            }
        }
        var composition = new
        {
            label,
            checkpoint = key,
            darkroom = Capture(drawing, view.RenderSize, FileFor("darkroom")),
            filmstrip = thumbnail is not null && thumbDrawing is not null
                ? Capture(thumbDrawing, thumbnail.RenderSize, FileFor("filmstrip"))
                : null,
            thumbnailStretch = thumbnail?.Stretch.ToString(),
            thumbnailSource = thumbnail?.Source is BitmapSource ? Path.GetFileName(FileFor("thumbnail-source")) : null,
            thumbnailSize = thumbnail?.Source is BitmapSource source ? new[] { source.PixelWidth, source.PixelHeight } : null,
            filmstripCapture = stripResult
        };
        if (thumbnail?.Source is BitmapSource bitmap) WritePng(bitmap, FileFor("thumbnail-source"));
        if (composition.filmstrip is null && !key.StartsWith("texture-after", StringComparison.Ordinal))
            throw new InvalidOperationException("The requested initial PhotoStrip composition cannot be measured. "+stripResult);
        return composition;
    }
}
