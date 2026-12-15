using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Views;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;

[TestClass, DoNotParallelize]
public sealed class Rc8PhotographyFolderWpfTests
{
    [TestMethod]
    public Task FolderWindowShowsPhysicalChildrenAndCanFilterWithoutWriting() => RunSta(async () =>
    {
        EnsureTestApplication();
        var root = Directory.CreateTempSubdirectory("rc8-picker-");
        root.CreateSubdirectory("造型 01"); root.CreateSubdirectory("造型 02");
        var view = new PhotographyFolderDialog("拍摄存储位置", root.FullName, Guid.NewGuid(), null, true);
        try
        {
            view.Show();
            var accept = (Button)view.FindName("Accept");
            for (int i=0;i<200 && !accept.IsEnabled;i++) await Task.Delay(25);
            Assert.IsTrue(accept.IsEnabled, ((TextBlock)view.FindName("Info")).Text);
            var list = (ListBox)view.FindName("ChildrenList");
            Assert.AreEqual(2, list.Items.Count);
            ((TextBox)view.FindName("Search")).Text="02";
            Assert.AreEqual(1, list.Items.Count); Assert.AreEqual("造型 02", list.Items[0]);
            Assert.AreEqual(0, root.GetFiles().Length);
            if (Environment.GetEnvironmentVariable("KITAO_RC8_PICKER_IMAGE") is { Length: >0 } path)
            {
                view.UpdateLayout(); var grid = (FrameworkElement)view.Content;
                var bounds = new Rect(0,0,grid.ActualWidth,grid.ActualHeight);
                var drawing = new DrawingVisual();
                using (var dc = drawing.RenderOpen())
                {
                    dc.DrawRectangle(view.Background,null,bounds);
                    dc.DrawRectangle(new VisualBrush(grid),null,bounds);
                }
                var image = new RenderTargetBitmap((int)Math.Ceiling(bounds.Width),(int)Math.Ceiling(bounds.Height),96,96,PixelFormats.Pbgra32);
                image.Render(drawing); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
                using var output = new FileStream(path,FileMode.CreateNew); png.Save(output);
            }
        }
        finally { view.Close(); root.Delete(true); }
    });
}
