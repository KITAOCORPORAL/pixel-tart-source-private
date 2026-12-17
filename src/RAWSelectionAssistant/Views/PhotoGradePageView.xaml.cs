using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;
namespace RAWSelectionAssistant.Views;
public partial class PhotoGradePageView:UserControl
{
 private ReferenceColorWorkspaceViewModel? model;
 public PhotoGradePageView()
 {
  InitializeComponent();
  CurrentParameters.MouseEnter += CheckHeldExposureAlt;
  CurrentParameters.PreviewMouseMove += CheckHeldExposureAlt;
  CurrentParameters.GotKeyboardFocus += CheckHeldExposureAlt;
  PhotoViewport.PreferDisplayedDimensions=true;
  PhotoViewport.State.Changed+=(_,_)=>{CheckExposureBrushGeometry();DrawGuides();DrawMaskOverlay();RequestVisiblePhotoDetail();};
  PhotoViewport.MatchedDrawingChanged+=(_,_)=>QueueBrushDrawingFeedback();
  AddHandler(Expander.ExpandedEvent,new RoutedEventHandler(SectionExpanded));
  AddHandler(Expander.CollapsedEvent,new RoutedEventHandler(SectionCollapsed));
  InitializePanelLayout();InitializeR53();InitializeR55Tray();
  PreviewKeyDown+=(_,e)=>
  {
   if(e.Handled||Keyboard.FocusedElement is TextBox or ComboBox||Keyboard.Modifiers!=ModifierKeys.Control)return;
   if(e.Key==Key.S){model?.SaveSessionCommand.Execute(null);e.Handled=true;}
   else if(e.Key==Key.E){OpenExport(this,new RoutedEventArgs());e.Handled=true;}
   else if(e.Key==Key.D0){PhotoViewport.State.Fit();e.Handled=true;}

  };
  DataContextChanged+=(_,_)=>Attach();
  PhotoViewport.LostMouseCapture+=(_,_)=>ClearPhotoPointerDrag();
  Loaded+=(_,_)=>Attach();
  Unloaded+=(_,_)=>Detach(cancel:true);
  IsVisibleChanged+=(_,_)=>{if(IsVisible)Attach();else Detach(cancel:true);};
 }
 private void Attach()
 {
  Detach(cancel:false);model=DataContext as ReferenceColorWorkspaceViewModel;
  parameterNodeId=model?.Editor.SelectedAdjustmentNode?.Id;
  AttachClippingWindow();
  model?.SetLightPrintPreviewVisible(EditModes.SelectedIndex==1);model?.EnableLightPrintWorkspace();
  // Weak subscription also covers controls constructed but never attached/unloaded.
  if(model is not null){PropertyChangedEventManager.AddHandler(model,Changed,string.Empty);PropertyChangedEventManager.AddHandler(model.Editor,MaskEditorChanged,string.Empty);PropertyChangedEventManager.AddHandler(model.Editor,R54EditorChanged,string.Empty);}
  PhotoViewport.LostMouseCapture-=MaskCaptureLost;PhotoViewport.LostMouseCapture+=MaskCaptureLost;

  RestorePanelLayout();model?.QueueFramePhotoPreviews();AttachR54Graph();Refresh();UpdateZones();ApplyR53Layout();RenderR53Resources();ConfigureMaskPanel();SynchronizeBrushDrawing();UpdateExposureBrushFeedback();
 }
 private void Detach(bool cancel)
 {
  DetachR54NodePreview();
  DetachClippingWindow();
  EndPhotoPointerDrag();
  ExitViewingTable();var presets=r53PresetCancellation;r53PresetCancellation=null;presets?.Cancel();StopMaskOverlay();CancelMaskStroke();r53MultiWindow?.Close();r53ResourceWindow?.Close();
  if(model is not null){PropertyChangedEventManager.RemoveHandler(model.Editor,MaskEditorChanged,string.Empty);PropertyChangedEventManager.RemoveHandler(model.Editor,R54EditorChanged,string.Empty);}
  ReleaseR53Compare();closeR53Inspection?.Invoke();
  if(model is not null){PropertyChangedEventManager.RemoveHandler(model,Changed,string.Empty);if(cancel){model.CancelFramePhotoPreviews();model.ExitInstantPresentationForLifecycle();}}

  PhotoViewport.RequestMatchedDraw(null);model=null;
 }
 private void UpdateZones()
 {
  if(ToneRatios is null)return;var z=model?.PreviewHistogram?.Zones;
  ToneRatios.Text=z is null?"暗部 —   阴影 —   中间调 —   亮部 —   高光 —":$"暗部{z.Ratios.Take(2).Sum():P0}  阴影{z.Ratios.Skip(2).Take(2).Sum():P0}  中间调{z.Ratios.Skip(4).Take(3).Sum():P0}  亮部{z.Ratios.Skip(7).Take(2).Sum():P0}  高光{z.Ratios.Skip(9).Sum():P0}";
 }
 // The visible photo page owns detail requests; the collapsed legacy page must not supply them.
 private void RequestVisiblePhotoDetail()
 {
  if(model is null||!IsVisible||!IsLoaded||PhotoViewport.ActualWidth<=0||PhotoViewport.ActualHeight<=0)return;
  var dpi=VisualTreeHelper.GetDpi(PhotoViewport).DpiScaleX;
  if(R54PreviewNodeId is not null){RequestR54NodeDetail();return;}
  if(model.IsProfessionalRaw)model.RequestProfessionalViewport(PhotoViewport.VisibleSourceRegion(),PhotoViewport.State.Zoom,dpi);
  else model.Editor.RequestPreviewZoom(PhotoViewport.State.Zoom,dpi);
 }
 private Point? panStart;
 private bool draggingPhotoSplit;
 private void FitPhoto(object sender,RoutedEventArgs e)=>PhotoViewport.State.Fit();
 private void ActualPhoto(object sender,RoutedEventArgs e)=>PhotoViewport.State.SetZoom(R54PreviewNodeId is null?1:1/VisualTreeHelper.GetDpi(PhotoViewport).DpiScaleX);
 private void ZoomOut(object sender,RoutedEventArgs e)=>PhotoViewport.State.SetZoom(PhotoViewport.State.Zoom/1.25);
 private void ZoomIn(object sender,RoutedEventArgs e)=>PhotoViewport.State.SetZoom(PhotoViewport.State.Zoom*1.25);
 private void PhotoWheel(object sender,MouseWheelEventArgs e){PhotoViewport.State.ZoomAbout(e.GetPosition(PhotoViewport),e.Delta>0?1.15:1/1.15);e.Handled=true;}
 private async void PhotoDown(object sender,MouseButtonEventArgs e)
 {
  PhotoViewport.Focus();
  var point=e.GetPosition(PhotoViewport);
  if(activeTool!="画笔")SetBrushFeedback(null);
  if(activeTool=="白平衡吸管"){SampleR55WhiteBalance(point);e.Handled=true;return;}
  if(model?.Editor.IsSampling==true){await SampleR54ColorAsync(point);e.Handled=true;return;}
  if(CropDown(point)||BeginMask(point)){e.Handled=true;return;}
  if(activeTool=="缩放"){PhotoViewport.State.ZoomAbout(point,Keyboard.Modifiers==ModifierKeys.Alt?.8:1.25);return;}
  if(e.ClickCount==2&&!HitsPhotoSplit(point)){PhotoViewport.State.Fit();return;}
  BeginPhotoPointerDrag(point,PhotoViewport.CaptureMouse);
  if(draggingPhotoSplit)e.Handled=true;
 }
 private void PhotoMove(object sender,MouseEventArgs e)
 {
  var point=e.GetPosition(PhotoViewport);
  if(CropMove(point)||MoveMask(point)){e.Handled=true;return;}
  if(draggingPhotoSplit)
  {
   if(!MovePhotoSplitDrag(point,e.LeftButton==MouseButtonState.Pressed,PhotoViewport.IsMouseCaptured))EndPhotoPointerDrag();
   e.Handled=true;return;
  }
  if(panStart is{} start&&e.LeftButton==MouseButtonState.Pressed){PhotoViewport.State.PanBy(point-start);panStart=point;}
 }
 private void PhotoUp(object sender,MouseButtonEventArgs e)
 {
  var point=e.GetPosition(PhotoViewport);
  if(CropUp()||EndExposureBrush(point)||EndMask()){e.Handled=true;return;}
  if(draggingPhotoSplit)
  {
   if(PhotoViewport.IsMouseCaptured&&CanDragPhotoSplit)model!.Editor.SplitPosition=point.X/PhotoViewport.ActualWidth;
   e.Handled=true;
  }
  EndPhotoPointerDrag();
 }
 private bool CanDragPhotoSplit => activeTool=="选择" && model is{IsLoading:false,ActiveTarget:not null,Editor:{IsSampling:false,EffectiveViewMode:"左右对比"}}
  && PhotoViewport is{Mode:"左右对比",Original:not null,Matched:not null,ActualWidth:>0};
 private bool HitsPhotoSplit(Point point) => CanDragPhotoSplit&&Math.Abs(point.X-PhotoViewport.ActualWidth*PhotoViewport.Split)<10;
 internal void BeginPhotoPointerDrag(Point point,Func<bool> capture)
 {
  ClearPhotoPointerDrag();
  if(HitsPhotoSplit(point)){draggingPhotoSplit=capture();return;}
  if(capture())panStart=point;
 }
 internal bool MovePhotoSplitDrag(Point point,bool leftButtonDown,bool ownsCapture)
 {
  if(!draggingPhotoSplit)return false;
  if(!leftButtonDown||!ownsCapture||!CanDragPhotoSplit||!double.IsFinite(point.X))
  {
   ClearPhotoPointerDrag();return false;
  }
  model!.Editor.SplitPosition=point.X/PhotoViewport.ActualWidth;
  return true;
 }
 internal void ClearPhotoPointerDrag(){draggingPhotoSplit=false;panStart=null;}
 private void EndPhotoPointerDrag(){ClearPhotoPointerDrag();if(PhotoViewport.IsMouseCaptured)PhotoViewport.ReleaseMouseCapture();}
 private void EditingModeChanged(object sender,SelectionChangedEventArgs e)
 {
  if(EditModes is null||!ReferenceEquals(e.Source,EditModes)||AdjustmentScroll is null)return;
  var i=EditModes.SelectedIndex;if(i<0)return;
  if(HistogramPanel is not null){HistogramPanel.Visibility=i==4?Visibility.Collapsed:Visibility.Visible;HistogramRow.Height=new GridLength(i==4?0:98);DrawGuides();}var panes=new[]{AdjustmentScroll,PaperScroll,LayersScroll,StylesScroll,VariantsScroll};
  for(int n=0;n<panes.Length;n++)panes[n].Visibility=i==n?Visibility.Visible:Visibility.Collapsed;
  if(FilmAction is not null)FilmAction.Visibility=i==1?Visibility.Visible:Visibility.Collapsed;if(PanelTitle is not null)PanelTitle.Text=new[]{"调整","光片","图层","风格","变体"}[Math.Clamp(i,0,4)];
  if(i==1&&r53ResourceTab!="即时胶片"){r53ResourceTab="即时胶片";RenderR53Resources();}
  ApplyR53Layout();SavePanelLayout();
  // Persist the newly selected tab before restoring draft controls. Their Layout
  // notifications must not reselect the tab we just left.
  model?.SetLightPrintPreviewVisible(i==1);
  if(i==1&&model is{} workspace){if(workspace.ActiveTarget?.RawDefinition is null)workspace.InstantEngineVersion="V3";workspace.RequestLightPrintPreview();}
 }
 private void FileMenu(object sender,RoutedEventArgs e)=>Menu(sender,("导入照片",model?.ChooseTargetCommand),("打开项目",model?.OpenSessionCommand),("保存项目",model?.SaveSessionCommand));
 private void EditMenu(object sender,RoutedEventArgs e)=>Menu(sender,("撤销",model?.PhotoGradeUndoCommand),("重做",model?.PhotoGradeRedoCommand));
 private void AdjustMenu(object sender,RoutedEventArgs e)=>ShowAdjust(sender,e);
 private void ViewMenu(object sender,RoutedEventArgs e){var m=new ContextMenu();void Add(string text,Action action){var i=new MenuItem{Header=text};i.Click+=(_,_)=>action();m.Items.Add(i);}Add("适合窗口",()=>PhotoViewport.State.Fit());Add("100%",()=>ActualPhoto(sender,e));Add("切换面板",()=>TogglePanel(sender,e));m.PlacementTarget=(UIElement)sender;m.IsOpen=true;}
 private void HelpMenu(object sender,RoutedEventArgs e){DiagnosticsSection.IsExpanded=true;EditModes.SelectedIndex=0;DiagnosticsSection.BringIntoView();}
 private void Menu(object sender,params (string,System.Windows.Input.ICommand?)[] items){var m=new ContextMenu();foreach(var (text,command)in items)m.Items.Add(new MenuItem{Header=text,Command=command});m.PlacementTarget=(UIElement)sender;m.IsOpen=true;}
 internal ContextMenu CreateComparisonMenu(){var m=new ContextMenu();if(model is not null)foreach(var c in model.PhotographerComparisonModes){var i=new MenuItem{Header=c.Label,Tag=c.Value};i.Click+=(_,_)=>{if(model is not null)model.PhotographerComparisonValue=c.Value;};m.Items.Add(i);}return m;}
 private void CompareMenu(object sender,RoutedEventArgs e){if(model is null)return;var m=CreateComparisonMenu();m.PlacementTarget=(UIElement)sender;m.IsOpen=true;}
 private void ShowVariants(object sender,RoutedEventArgs e)=>EditModes.SelectedIndex=4;
 private void ShowAdjust(object sender,RoutedEventArgs e)=>EditModes.SelectedIndex=0;
 private void TogglePanel(object sender,RoutedEventArgs e){if(EditModes.SelectedIndex==1){EditModes.SelectedIndex=0;}var open=RightPanel.Visibility!=Visibility.Visible;if(IsR53Compact(R53PageWidth-R53RailWidth))r53CompactPanelOpen=open;else r53WidePanelOpen=open;ApplyR53Layout();SavePanelLayout();}
 private void SelectTool(object sender,RoutedEventArgs e){if(cropPanel is not null)cropPanel.Visibility=Visibility.Collapsed;CropOverlay.Children.Clear();CancelMaskStroke();SetBrushFeedback(null);activeTool="选择";ToolLabel.Text=activeTool;PhotoViewport.Cursor=Cursors.Arrow;DrawMaskOverlay();}
 private void HandTool(object sender,RoutedEventArgs e){CancelMaskStroke();SetBrushFeedback(null);activeTool="抓手";ToolLabel.Text=activeTool;PhotoViewport.Cursor=Cursors.Hand;DrawMaskOverlay();}
 private void ZoomTool(object sender,RoutedEventArgs e){CancelMaskStroke();SetBrushFeedback(null);activeTool="缩放";ToolLabel.Text=activeTool;PhotoViewport.Cursor=Cursors.Cross;DrawMaskOverlay();}
 private void ClearSceneMask(object sender,RoutedEventArgs e)=>model?.ClearSceneExposureMask();
 private void BindSceneMask(object sender,RoutedEventArgs e)=>model?.BindSceneExposureMask();
 private void CameraI2(object sender,RoutedEventArgs e){if(model is not null)model.LightPrintCamera="i-2";}
 private void CameraSX70(object sender,RoutedEventArgs e){if(model is not null)model.LightPrintCamera="SX-70";}
 private async void OpenExport(object sender,RoutedEventArgs e){if(model is null)return;await model.PrepareR53MainExportAsync();var window=new DarkroomExportDialog(model){Owner=Window.GetWindow(this)};window.ShowDialog();}
 private void Changed(object? sender,PropertyChangedEventArgs e)
 {
  if(e.PropertyName==nameof(ReferenceColorWorkspaceViewModel.RawPreviewQuality) && model?.RawPreviewQuality=="精细" && model.IsProfessionalRaw) RequestVisiblePhotoDetail();
  if(e.PropertyName==nameof(ReferenceColorWorkspaceViewModel.ActiveTarget) || model?.IsLoading==true || model?.IsExporting==true) EndClippingPreview();
  if(e.PropertyName is nameof(ReferenceColorWorkspaceViewModel.ActiveTarget) or nameof(ReferenceColorWorkspaceViewModel.IsLoading) or nameof(ReferenceColorWorkspaceViewModel.IsLightPrintLocked)){if(developedSummary is not null){RightPanel.Children.Remove(developedSummary);developedSummary=null;}r54Graph?.RefreshDevelopedStage();}
  if(draggingPhotoSplit&&(e.PropertyName==nameof(ReferenceColorWorkspaceViewModel.ActiveTarget)||!CanDragPhotoSplit))EndPhotoPointerDrag();
  if(e.PropertyName==nameof(ReferenceColorWorkspaceViewModel.Layout)&&!savingPanelLayout){RestorePanelLayout();ApplyR53Layout();}
  if(e.PropertyName==nameof(ReferenceColorWorkspaceViewModel.R53Professional))ApplyR53Layout();
  if(e.PropertyName==nameof(ReferenceColorWorkspaceViewModel.R53SaveStatus)&&model?.R53SaveStatus=="已保存"&&EditModes.SelectedIndex==1)Dispatcher.BeginInvoke(new Action(()=>{if(IsVisible&&EditModes.SelectedIndex==1)model?.RequestLightPrintPreview();}));
  if(e.PropertyName==nameof(ReferenceColorWorkspaceViewModel.PhotoMaskColor))Refresh();
   if(e.PropertyName is nameof(ReferenceColorWorkspaceViewModel.RawLocalEditing) or nameof(ReferenceColorWorkspaceViewModel.ActiveTarget)){if(e.PropertyName==nameof(ReferenceColorWorkspaceViewModel.ActiveTarget)){StopMaskOverlay();cropStart=cropEnd=null;CropOverlay.Children.Clear();if(cropPanel is not null)cropPanel.Visibility=Visibility.Collapsed;}ConfigureMaskPanel();}
  if(e.PropertyName==nameof(ReferenceColorWorkspaceViewModel.PreviewHistogram))UpdateZones();
  if(e.PropertyName==nameof(ReferenceColorWorkspaceViewModel.LayerThumbnailContext))r54Graph?.InvalidateVisual();
  if(e.PropertyName is nameof(ReferenceColorWorkspaceViewModel.ActiveTarget) or nameof(ReferenceColorWorkspaceViewModel.LayerThumbnailContext) or nameof(ReferenceColorWorkspaceViewModel.IsLightPrintLocked)){RenderR53Resources();if(e.PropertyName is nameof(ReferenceColorWorkspaceViewModel.ActiveTarget) or nameof(ReferenceColorWorkspaceViewModel.IsLightPrintLocked))r54Graph?.RefreshDevelopedStage();else r54Graph?.InvalidateVisual();}
  if(e.PropertyName is nameof(ReferenceColorWorkspaceViewModel.ActiveTarget) or nameof(ReferenceColorWorkspaceViewModel.IsLoading) or nameof(ReferenceColorWorkspaceViewModel.IsExporting) or nameof(ReferenceColorWorkspaceViewModel.IsInstantGenerating))UpdateExposureBrushFeedback();
  DrawMaskOverlay();
  // A newly imported ordinary photo restores the historical default engine. The
  // photographer's selected Polaroid tab must still be ready without version knowledge.
  if(e.PropertyName==nameof(ReferenceColorWorkspaceViewModel.InstantEngineVersion)&&model?.ActiveTarget is{} target&&target.RawDefinition is null&&EditModes.SelectedItem==PolaroidTab&&model.InstantEngineVersion!="V3")model.InstantEngineVersion="V3";
 }
 private bool switchingVariant;
 private (Guid Target,Guid Version)? pendingVariant;
 private async void VariantPicked(object sender,SelectionChangedEventArgs e)
 {
  var workspace=model;
  if(!ReferenceEquals(e.Source,sender)||workspace is null||e.AddedItems.Count==0||
     HistoryVersions.SelectedItem is not StudioEditVersion version||version.Archived||
     workspace.ActiveTarget is not {} target||target.ActiveEditVersionId==version.Id||!target.EditVersions.Contains(version)||
     workspace.IsExporting||workspace.IsInstantGenerating)return;
  if(workspace.IsLoading&&!switchingVariant)return;
  pendingVariant=(target.Id,version.Id);
  if(switchingVariant)return;
  switchingVariant=true;
  try
  {
   while(pendingVariant is {} next)
   {
    pendingVariant=null;
    if(!ReferenceEquals(model,workspace)||workspace.ActiveTarget is not {} current||current.Id!=next.Target||
       workspace.IsExporting||workspace.IsInstantGenerating||!current.EditVersions.Any(v=>v.Id==next.Version&&!v.Archived))break;
    if(current.ActiveEditVersionId!=next.Version)await workspace.SwitchEditVersionAsync(next.Version);
   }
  }
  finally{switchingVariant=false;pendingVariant=null;}
 }
 private void ApplyScheme(object sender,RoutedEventArgs e){if(model is null)return;model.Editor.RequestApplySchemeCommand.Execute(null);if(model.Editor.SchemeSwitchOpen){var choice=ThemedMessageDialog.ShowSaveDiscardCancel(Window.GetWindow(this),"切换色彩方案","当前调整未保存。保存当前方案、放弃修改后切换，或取消并保持当前照片。");if(choice==SaveDiscardCancelChoice.Save)model.Editor.SaveAndApplySchemeCommand.Execute(null);else if(choice==SaveDiscardCancelChoice.Discard)model.Editor.DiscardAndApplySchemeCommand.Execute(null);else model.Editor.CancelSchemeSwitchCommand.Execute(null);}}
 private string activeTool="选择";private bool solo;
 private void GuidesChanged(object sender,SelectionChangedEventArgs e)=>DrawGuides();
 private void GuideSizeChanged(object sender,SizeChangedEventArgs e)=>DrawGuides();
 private void DrawGuides()
 {
  if(GuideOverlay is null||PhotoViewport is null)return;GuideOverlay.Children.Clear();if(GuideChoice?.SelectedIndex is not >0)return;
  var rect=PhotoViewport.State.ImageRect(new Rect(PhotoViewport.RenderSize));if(rect.IsEmpty||rect.Width<=0||rect.Height<=0)return;var origin=PhotoViewport.TranslatePoint(new Point(),GuideOverlay);rect.Offset(origin.X,origin.Y);
  var fractions=GuideChoice.SelectedIndex==1?new[]{1d/3,2d/3}:new[]{.5};foreach(var f in fractions){Line(rect.Left+rect.Width*f,rect.Top,rect.Left+rect.Width*f,rect.Bottom);Line(rect.Left,rect.Top+rect.Height*f,rect.Right,rect.Top+rect.Height*f);}
  void Line(double x1,double y1,double x2,double y2){if(!double.IsFinite(x1+y1+x2+y2))return;GuideOverlay.Children.Add(new System.Windows.Shapes.Line{X1=x1,Y1=y1,X2=x2,Y2=y2,Stroke=new SolidColorBrush(Color.FromArgb(120,255,255,255)),StrokeThickness=1});}
 }
 private void SectionExpanded(object sender,RoutedEventArgs e)
 {
  if(restoringPanelLayout||e.OriginalSource is not Expander chosen)return;
  if(solo&&VisualTreeHelper.GetParent(chosen) is StackPanel group)
   foreach(var section in group.Children.OfType<Expander>())if(section!=chosen)section.IsExpanded=false;
  SavePanelLayout();
 }
 private void SectionCollapsed(object sender,RoutedEventArgs e){if(!restoringPanelLayout)SavePanelLayout();}
 private void PanelMenu(object sender,RoutedEventArgs e)
 {
  var menu=new ContextMenu();var single=new MenuItem{Header="Solo 模式 · 每次只展开一个区块",IsCheckable=true,IsChecked=solo};
  single.Click+=(_,_)=>SetSolo(single.IsChecked);menu.Items.Add(single);
  void Add(string label,Action action){var item=new MenuItem{Header=label};item.Click+=(_,_)=>action();menu.Items.Add(item);}
  Add("全部展开",()=>SetSectionsExpanded(true));Add("全部折叠",()=>SetSectionsExpanded(false));
  var order=new MenuItem{Header="区块顺序"};
  foreach(var section in CurrentPanelGroup()?.Children.OfType<Expander>()??[])
  {
   var row=new MenuItem{Header=section.Header};var up=new MenuItem{Header="上移"};var down=new MenuItem{Header="下移"};
   var siblings=((StackPanel)section.Parent).Children.OfType<Expander>().ToArray();
   up.IsEnabled=section!=siblings[0];down.IsEnabled=section!=siblings[^1];
   up.Click+=(_,_)=>MoveSection(section,-1);down.Click+=(_,_)=>MoveSection(section,1);row.Items.Add(up);row.Items.Add(down);order.Items.Add(row);
  }
  order.IsEnabled=order.Items.Count>0;menu.Items.Add(order);
  menu.Items.Add(new Separator());Add("面板宽度 · 304 px",()=>{PanelColumn.Width=new GridLength(304);SavePanelLayout();});
  Add("隐藏工具面板",()=>TogglePanel(sender,e));menu.PlacementTarget=(UIElement)sender;menu.IsOpen=true;
 }
 private void RatePhoto(object sender,RoutedEventArgs e){if(sender is Button{DataContext:ReferenceTargetItem target,Tag:string number}&&int.TryParse(number,out var rating))target.Rating=rating;}

 private void Refresh()
 {
  PhotoViewport.FocusVisualStyle=null;PhotoViewport.ToolTip="滚轮缩放 · 拖动平移 · 双击适合窗口";
  OrderedSteps.BorderBrush=model?.PhotoMaskColor switch{"Yellow"=>Brushes.Yellow,"Magenta"=>Brushes.Magenta,"White"=>Brushes.White,_=>Brushes.Cyan};
  OrderedSteps.BorderThickness=new Thickness(0);
 }
}
