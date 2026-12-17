using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;
namespace RAWSelectionAssistant.Views;
public partial class PhotoGradePageView
{
 private bool cropAngleSync;private Slider? cropAngle;private Border? cropPanel;private Point? cropStart,cropEnd;private string cropAspect="自由";
 internal Task CropToolWork { get; private set; } = Task.CompletedTask;
 private long cropRequest;
 private ReferenceColorWorkspaceViewModel? cropDragOwner;
 private ReferenceTargetItem? cropDragTarget;
 private Guid? cropDragVariant;
 // Routed events cannot be awaited by their caller. Publish the entire operation,
 // including error handling, before the event returns so lifecycle/tests can join it.
 private void CropTool(object sender,RoutedEventArgs e)=>CropToolWork=Task.WhenAll(CropToolWork,EnterCropToolAsync());
 private async Task EnterCropToolAsync()
 {
  var request=++cropRequest;var owner=model;var target=owner?.ActiveTarget;
  CancelMaskStroke();SetBrushFeedback(null);cropStart=cropEnd=null;CropOverlay.Children.Clear();
  activeTool="裁切";ToolLabel.Text="裁切";PhotoViewport.Cursor=Cursors.Cross;
  if(cropPanel is not null)cropPanel.Visibility=Visibility.Collapsed;
  bool SameRequest()=>request==cropRequest&&ReferenceEquals(model,owner)&&ReferenceEquals(DataContext,owner)
   &&owner is not null&&target is not null&&ReferenceEquals(owner.ActiveTarget,target)&&activeTool=="裁切";
  try
  {
   var ready=owner is not null&&target is not null&&await owner.EnsureGeometryEditingAsync();
   if(!SameRequest())return;
   if(!ready||!TryCropContext(out var current,out _))
   {ToolHint.Text="当前版本不能裁剪；原片、锁定或未适配配方保持不变。";return;}
   if(cropPanel is null)CreateCropPanel();
   if(cropAngle is not null){cropAngleSync=true;try{cropAngle.Value=current.ActiveTarget!.RawDefinition!.Geometry?.StraightenDegrees??0;}finally{cropAngleSync=false;}}
   cropPanel!.Visibility=Visibility.Visible;ToolHint.Text="拖动裁剪框 · 选择比例 · 完成";
  }
  catch(OperationCanceledException){}
  catch(Exception error)when(error is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException or System.Runtime.InteropServices.COMException)
  {if(SameRequest())ToolHint.Text="裁剪准备失败，原版本保持不变："+error.Message;}
 }
 private bool TryCropContext(out ReferenceColorWorkspaceViewModel owner,out ReferenceTargetItem target)
 {
  owner=model!;target=owner?.ActiveTarget!;
  return owner is not null&&target is not null&&ReferenceEquals(DataContext,owner)&&activeTool=="裁切"
   &&!owner.IsLoading&&!owner.IsExporting&&!owner.IsInstantGenerating&&!owner.Editor.ReadOnlyTarget
   &&owner.LocalOutputEditing&&target.LinearRawMaster is not null&&target.RawDefinition is not null;
 }
 private void CreateCropPanel()
 {
  var bar=new WrapPanel();var ratio=new ComboBox{ItemsSource=new[]{"自由","原比例","1:1","4:3","3:2","16:9"},SelectedIndex=0,Width=85};ratio.SelectionChanged+=(_,_)=>cropAspect=ratio.SelectedItem as string??"自由";bar.Children.Add(ratio);
  void Add(string title,Action action){var b=new Button{Content=title};b.Click+=(_,_)=>action();bar.Children.Add(b);}
  Add("旋转90°",()=>{if(!TryCropContext(out var owner,out var target))return;var g=target.RawDefinition!.Geometry??new();owner.SetRawOutputGeometry(g with{QuarterTurns=(g.QuarterTurns+1)%4});});
  Add("翻转",()=>{if(!TryCropContext(out var owner,out var target))return;var g=target.RawDefinition!.Geometry??new();owner.SetRawOutputGeometry(g with{FlipHorizontal=!g.FlipHorizontal});});
  var angle=new Slider{Minimum=-15,Maximum=15,Width=100,ToolTip="拉直角度（±15°），黑色越界；裁剪可去除边缘"};cropAngle=angle;
  angle.ValueChanged+=(_,_)=>{if(!cropAngleSync&&TryCropContext(out var owner,out _))owner.SetOutputStraighten(angle.Value);};bar.Children.Add(angle);
  Add("重置",()=>{if(!TryCropContext(out var owner,out _))return;owner.SetRawOutputGeometry(owner.RasterGeometryEditing?new ProfessionalRawGeometry(Version:2):null);cropAngleSync=true;try{angle.Value=0;}finally{cropAngleSync=false;}cropStart=cropEnd=null;DrawCrop();});
  Add("完成",()=>{++cropRequest;cropPanel!.Visibility=Visibility.Collapsed;activeTool="选择";ToolLabel.Text="选择";cropStart=cropEnd=null;CropOverlay.Children.Clear();});
  cropPanel=new Border{Child=bar,Background=new SolidColorBrush(Color.FromArgb(230,29,29,32)),Padding=new Thickness(6),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,8,0,0)};ViewerArea.Children.Add(cropPanel);Panel.SetZIndex(cropPanel,20);
 }
 private bool CropDown(Point point){if(!TryCropContext(out var owner,out var target))return false;var rect=PhotoViewport.State.ImageRect(new Rect(PhotoViewport.RenderSize));if(rect.IsEmpty||rect.Width<=0||rect.Height<=0||!rect.Contains(point))return true;cropDragOwner=owner;cropDragTarget=target;cropDragVariant=target.ActiveEditVersionId;cropStart=cropEnd=new(Math.Clamp((point.X-rect.Left)/rect.Width,0,1),Math.Clamp((point.Y-rect.Top)/rect.Height,0,1));PhotoViewport.CaptureMouse();return true;}
 private bool CropMove(Point point){if(activeTool!="裁切"||cropStart is null)return false;if(!CropDragCurrent()){cropStart=cropEnd=null;CropOverlay.Children.Clear();return true;}var rect=PhotoViewport.State.ImageRect(new Rect(PhotoViewport.RenderSize));cropEnd=new(Math.Clamp((point.X-rect.Left)/rect.Width,0,1),Math.Clamp((point.Y-rect.Top)/rect.Height,0,1));DrawCrop();return true;}
 private bool CropUp(){if(activeTool!="裁切"||cropStart is not{} a||cropEnd is not{} b)return false;PhotoViewport.ReleaseMouseCapture();if(!CropDragCurrent()){cropStart=cropEnd=null;CropOverlay.Children.Clear();return true;}double x=Math.Min(a.X,b.X),y=Math.Min(a.Y,b.Y),w=Math.Abs(a.X-b.X),h=Math.Abs(a.Y-b.Y);if(w<.01||h<.01){cropStart=null;return true;}var g=model!.ActiveTarget!.RawDefinition!.Geometry??new();var size=ProfessionalRawPipeline.OutputSize(model.ActiveTarget.LinearRawMaster!,model.ActiveTarget.RawDefinition);double ratio=cropAspect switch{"1:1"=>1,"4:3"=>4d/3,"3:2"=>1.5,"16:9"=>16d/9,"原比例"=>(double)size.Width/size.Height,_=>0};if(ratio>0){double normalized=ratio*size.Height/size.Width;if(w/h>normalized)w=h*normalized;else h=w/normalized;}
  var cropBasis=g with{StraightenDegrees=0};var corners=new[]{cropBasis.Source(x,y),cropBasis.Source(x+w,y),cropBasis.Source(x,y+h),cropBasis.Source(x+w,y+h)};double left=corners.Min(p=>p.X),top=corners.Min(p=>p.Y);model.SetRawOutputGeometry(g with{X=left,Y=top,Width=corners.Max(p=>p.X)-left,Height=corners.Max(p=>p.Y)-top});cropStart=cropEnd=null;CropOverlay.Children.Clear();return true;
 }
 private bool CropDragCurrent()=>TryCropContext(out var owner,out var target)&&ReferenceEquals(owner,cropDragOwner)&&ReferenceEquals(target,cropDragTarget)&&target.ActiveEditVersionId==cropDragVariant;
 private void DrawCrop(){CropOverlay.Children.Clear();if(cropStart is not{} a||cropEnd is not{} b)return;var r=PhotoViewport.State.ImageRect(new Rect(PhotoViewport.RenderSize));var offset=PhotoViewport.TranslatePoint(new Point(),CropOverlay);var shape=new Rectangle{Width=Math.Abs(a.X-b.X)*r.Width,Height=Math.Abs(a.Y-b.Y)*r.Height,Stroke=Brushes.White,StrokeThickness=1,Fill=new SolidColorBrush(Color.FromArgb(25,110,155,145))};Canvas.SetLeft(shape,r.Left+offset.X+Math.Min(a.X,b.X)*r.Width);Canvas.SetTop(shape,r.Top+offset.Y+Math.Min(a.Y,b.Y)*r.Height);CropOverlay.Children.Add(shape);}
}
