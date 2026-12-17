using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PixelTart.Modules.AssetLibrary;
namespace RAWSelectionAssistant.WpfTests;
[TestClass,DoNotParallelize]
public sealed class Rc83ThumbnailLifecycleTests
{
 [TestMethod] public Task UnloadedRequestMustDrainAndReloadWithoutBindingChangeAndCannotOverwriteNewFrame()=>AssetLibraryP3PerformanceDiagnosticsTests.RunSta(async()=>
 {
  var root=Path.Combine(Path.GetTempPath(),"rc83-thumbnail-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);var path=Path.Combine(root,"test.png");File.WriteAllBytes(path,[1]);var provider=new Provider();var scope=new Grid();var image=new Image();scope.Children.Add(image);AsyncThumbnail.SetScopedProvider(scope,provider);
  try{
   AsyncThumbnail.SetSourcePath(image,path);await provider.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));image.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));Assert.AreEqual(0,AsyncThumbnail.PendingRequestCount);scope.Children.Remove(image);
   var drain=AsyncThumbnail.CancelAndDrainAsync(scope);Assert.IsFalse(drain.IsCompleted,"Unloaded publication is gone, but the provider still owns in-flight work.");
   scope.Children.Add(image);image.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));await Wait(()=>ReferenceEquals(image.Source,provider.NewBitmap));Assert.AreEqual(2,provider.Calls,"Same bound path must load again after virtualized return.");
   provider.Release.TrySetResult();await drain;await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);Assert.AreSame(provider.NewBitmap,image.Source,"The retired old request cannot overwrite the restarted image.");await AsyncThumbnail.CancelAndDrainAsync(scope);Assert.AreEqual(0,AsyncThumbnail.PendingRequestCount);scope.Children.Remove(image);
  }finally{provider.Release.TrySetResult();await AsyncThumbnail.CancelAndDrainAsync(scope);Directory.Delete(root,true);}
 });
 static async Task Wait(Func<bool> done){using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));while(!done())await Task.Delay(10,timeout.Token);}
 sealed class Provider:IAssetThumbnailProvider{
 public int Calls;public TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);public TaskCompletionSource Release=new(TaskCreationOptions.RunContinuationsAsynchronously);public BitmapSource NewBitmap=Make(220);
 public async Task<AssetThumbnailResult> GetAsync(AssetThumbnailRequest request,CancellationToken token=default){var n=Interlocked.Increment(ref Calls);if(n==1){Started.TrySetResult();await Release.Task;return new(AssetThumbnailState.Available,Make(10));}return new(AssetThumbnailState.Available,NewBitmap);}
 static BitmapSource Make(byte b){var a=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{b,0,0,255},4);a.Freeze();return a;}}
}