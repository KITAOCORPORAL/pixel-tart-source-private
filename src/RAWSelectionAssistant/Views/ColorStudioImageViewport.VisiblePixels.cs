using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RAWSelectionAssistant.Views;

public sealed partial class ColorStudioImageViewport
{
    private sealed class VisiblePixels
    {
        public Int32Rect Region;
        public BitmapSource? Bitmap;
    }

    private readonly ConditionalWeakTable<BitmapSource, VisiblePixels> _visibleRgb24 = new();

    internal bool TryGetVisibleRgb24(BitmapSource image, Rect extent, Rect clip, out BitmapSource? pixels, out Rect destination)
    {
        pixels = null;
        destination = Rect.Empty;
        if (!image.IsFrozen || image.Format != PixelFormats.Rgb24 ||
            (long)image.PixelWidth * image.PixelHeight <= 4L * 1024 * 1024 || extent.IsEmpty ||
            extent.Width < image.PixelWidth * .5 || extent.Height < image.PixelHeight * .5) return false;
        var visible = Rect.Intersect(clip, extent);
        if (visible.IsEmpty || visible.Width <= 0 || visible.Height <= 0) return false;
        double sx = extent.Width / image.PixelWidth, sy = extent.Height / image.PixelHeight;
        // Two source pixels of overlap keep WPF interpolation continuous at fractional pans and split edges.
        int left = Math.Max(0, (int)Math.Floor((visible.Left - extent.Left) / sx) - 2);
        int top = Math.Max(0, (int)Math.Floor((visible.Top - extent.Top) / sy) - 2);
        int right = Math.Min(image.PixelWidth, (int)Math.Ceiling((visible.Right - extent.Left) / sx) + 2);
        int bottom = Math.Min(image.PixelHeight, (int)Math.Ceiling((visible.Bottom - extent.Top) / sy) + 2);
        if (left >= right || top >= bottom || (long)(right-left)*(bottom-top)*2 >= (long)image.PixelWidth*image.PixelHeight) return false;
        var region = new Int32Rect(left, top, right-left, bottom-top);
        var slot = _visibleRgb24.GetOrCreateValue(image);
        if (slot.Bitmap is null || slot.Region != region)
        {
            int stride = checked(region.Width * 3);
            var buffer = GC.AllocateUninitializedArray<byte>(checked(stride * region.Height));
            image.CopyPixels(region, buffer, stride, 0);
            // CroppedBitmap retains the full source; detach before handing the tile to the composition layer.
            var tile = BitmapSource.Create(region.Width,region.Height,image.DpiX,image.DpiY,PixelFormats.Rgb24,null,buffer,stride);
            tile.Freeze();
            slot.Region = region;
            slot.Bitmap = tile;
        }
        pixels = slot.Bitmap;
        destination = new Rect(extent.Left+left*sx, extent.Top+top*sy, region.Width*sx, region.Height*sy);
        return true;
    }
}
