using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.FreeCanvas;

namespace PixelTart.Modules.AssetLibrary.FreeCanvas;

/// <summary>Retained document rendering with shared previews; no image encoding or source writes.</summary>
public sealed class FreeCanvasSurface : FrameworkElement
{
    private readonly IAssetPreviewProvider _provider;
    private readonly Dictionary<Guid, BitmapSource> _images = [];
    private readonly Dictionary<Guid, int> _widths = [];
    private readonly HashSet<(Guid Id,long Generation)> _loading = [];
    private readonly Dictionary<Guid,string> _sourceErrors=[];
    // Use the same typed key before and after the debounce. Layout-only edits must not
    // evict pixels, and a different library or planning copy must not inherit them.
    private readonly record struct PreviewIdentity(string? PlanningRoot, string Path, Guid Library, Guid? Asset, string Hash)
    {
        internal static PreviewIdentity From(CanvasObject item) => item.PlanningSource is { } source
            ? new(source.PlanningRoot, source.Copy.RelativePath, Guid.Empty, null, source.Copy.Sha256)
            : new(null, item.SourcePath, item.LibraryId, item.AssetId, item.ContentHash);
    }
    private readonly Dictionary<Guid, PreviewIdentity> _ownedKeys = [];
    private readonly System.Windows.Threading.DispatcherTimer _previewDebounce=new(){Interval=TimeSpan.FromMilliseconds(80)};
    private CancellationTokenSource? _previewCancellation;
    private bool _suspended, _released;
    private readonly HashSet<Task> _previewTasks = [];
    private Task? _releaseTask;
    public int PendingPreviewCount => _previewTasks.Count;
    public bool IsReleased => _released;
    private Guid? _previewCanvasId;
    private long _previewGeneration;
    public long OwnedDecodeCount {get;private set;}
    public long PreviewRequestCount {get;private set;}
    public IReadOnlyDictionary<Guid,string> SourceErrors=>_sourceErrors;
    private Point _last, _start;
    private string? _gesture;
    private CanvasBounds? _marquee;
    private double _zoom = 1;
    private bool _isFit;
    private bool _fitSelection;
    public Vector Pan => _pan;
    public bool IsFit => _isFit;
    private Vector _pan = new(80, 70);
    private bool _space;
    private double _rotationTotal, _rotationApplied;
    private Point _resizeAnchor;
    private Vector _resizeVector;
    public FreeCanvasSurface(CanvasEditor editor, IAssetPreviewProvider provider)
    {
        Editor = editor; _provider = provider; Focusable = true; ClipToBounds = true; AllowDrop = true;
        _previewDebounce.Tick+=(_,_)=>{_previewDebounce.Stop();_=RunPreviewAsync(false);};
        Editor.Changed += EditorChanged;
        Unloaded+=(_,_)=>SuspendPreviews();
        Loaded+=(_,_)=>ResumePreviews();
        SizeChanged += (_, _) => { if (_isFit) Fit(_fitSelection); else InvalidateVisual(); };
    }
    public CanvasEditor Editor { get; }
    public string BrushStatus{get;private set;}="每笔一次最大覆盖；不同笔迹按source-over叠加";
    public string BrushColor{get;set;}="#E94656";public double BrushSize{get;set;}=24;public double BrushOpacity{get;set;}=.8;public double BrushHardness{get;set;}=.8;private readonly List<CanvasBrushPoint> brushPoints=[];private Guid? brushLayer;
    public string Tool { get; set; } = "选择";
    public bool CropMode { get; private set; }
    public CanvasCrop PendingCrop { get; set; } = new();
    public double Zoom => _zoom;
    public event EventHandler? ViewChanged;
    public event EventHandler? ContextRequested;
    public event EventHandler? TextEditRequested;
    public IReadOnlyDictionary<Guid, BitmapSource> LoadedPreviews => _images;
    public Point ScreenToWorld(Point point) => new((point.X - _pan.X) / _zoom, (point.Y - _pan.Y) / _zoom);
    public Point WorldToScreen(Point point) => new(point.X * _zoom + _pan.X, point.Y * _zoom + _pan.Y);
    public Func<CanvasObject, Task<string?>>? ResolveSource { get; set; }
    private void EditorChanged(object? sender, EventArgs e) { if (_released || _suspended) return; InvalidateVisual(); SchedulePreviews(); }
    public void SuspendPreviews() { _suspended = true; ++_previewGeneration; _previewDebounce.Stop(); _previewCancellation?.Cancel(); }
    public void ResumePreviews() { if (_released) return; _suspended = false; SchedulePreviews(); }
    public Task DrainPreviewsAsync() => Task.WhenAll(_previewTasks.ToArray().Select(async task => { try { await task; } catch(OperationCanceledException) { } }));
    public Task ReleaseAsync() => _releaseTask ??= ReleaseCoreAsync();
    private async Task ReleaseCoreAsync()
    {
        _released = true; SuspendPreviews(); Editor.Changed -= EditorChanged;
        try { await DrainPreviewsAsync(); }
        finally { _previewCancellation?.Dispose(); _previewCancellation = null; _images.Clear(); _widths.Clear(); _loading.Clear(); _ownedKeys.Clear(); _sourceErrors.Clear(); ResolveSource = null; InvalidateVisual(); }
    }
    private bool Current(long generation, CanvasDocument document, CancellationToken token) => !_released && !_suspended && !token.IsCancellationRequested && generation == _previewGeneration && ReferenceEquals(document, Editor.Document);
    private async Task RunPreviewAsync(bool revalidate)
    {
        if (_released || _suspended) return;
        var task = LoadPreviewsCoreAsync(revalidate); _previewTasks.Add(task);
        try { await task; } catch (OperationCanceledException) { } finally { _previewTasks.Remove(task); }
    }
    private void SchedulePreviews()
    {
        if (_released || _suspended) return;
        foreach(var item in Editor.Document.Objects.Where(x=>x.IsImage))
        {
            var key=PreviewIdentity.From(item);
            if(_previewCanvasId!=Editor.Document.CanvasId||_ownedKeys.GetValueOrDefault(item.ObjectId)!=key){_images.Remove(item.ObjectId);_widths.Remove(item.ObjectId);_sourceErrors.Remove(item.ObjectId);}
        }
        _previewDebounce.Stop();_previewDebounce.Start();
    }
    public Task LoadPreviewsAsync(){_previewDebounce.Stop();return RunPreviewAsync(true);}
    private async Task LoadPreviewsCoreAsync(bool revalidate)
    {
        _previewCancellation?.Cancel();using var cancellation=new CancellationTokenSource();_previewCancellation=cancellation;var token=cancellation.Token;
        try
        {
        PreviewRequestCount++;
        var generation=++_previewGeneration;
        var document=Editor.Document;
        if(_previewCanvasId!=document.CanvasId){_images.Clear();_widths.Clear();_ownedKeys.Clear();_sourceErrors.Clear();_previewCanvasId=document.CanvasId;}
        foreach(var id in _sourceErrors.Keys.Where(id=>!Editor.Document.Objects.Any(x=>x.ObjectId==id)).ToArray())_sourceErrors.Remove(id);
        var currentIds=Editor.Document.Objects.Select(item=>item.ObjectId).ToHashSet();
        foreach(var id in _images.Keys.Where(id=>!currentIds.Contains(id)).ToArray()){_images.Remove(id);_widths.Remove(id);}
        foreach(var id in _ownedKeys.Keys.Where(id=>!currentIds.Contains(id)).ToArray())_ownedKeys.Remove(id);
        var viewport=new Rect(ScreenToWorld(new(-300,-300)),ScreenToWorld(new(Math.Max(1,ActualWidth)+300,Math.Max(1,ActualHeight)+300)));
        foreach (var item in Editor.Document.Objects.Where(item => item.IsImage && (ActualWidth==0 || viewport.IntersectsWith(new Rect(item.X,item.Y,item.Width,item.Height)))).Take(128).ToArray())
        {
            if(!Current(generation,document,token))break;
            var sourceKey=PreviewIdentity.From(item);
            if(_ownedKeys.GetValueOrDefault(item.ObjectId)!=sourceKey){_images.Remove(item.ObjectId);_widths.Remove(item.ObjectId);_sourceErrors.Remove(item.ObjectId);_ownedKeys[item.ObjectId]=sourceKey;}
            if(item.PlanningSource is {} owned)
            {
                if(!revalidate&&_images.ContainsKey(item.ObjectId))continue;
                // Never use IAssetPreviewProvider/offline caches for a planning-owned source.
                // Revalidate even if an in-memory preview already exists; errors erase it.
                var snapshot=Editor.Document;
                try
                {
                    var copy=owned.Bind();
                    OwnedDecodeCount++;var bitmap=await Task.Run(()=>CanvasPixelRenderer.ReadSource(item,token,1024),token);
                    if(!Current(generation,snapshot,token))continue;
                    _images[item.ObjectId]=bitmap;_sourceErrors.Remove(item.ObjectId);TrimPreviews(item.ObjectId);
                }
                catch(OperationCanceledException)when(token.IsCancellationRequested){return;}
                catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException or System.Runtime.InteropServices.COMException)
                {if(Current(generation,snapshot,token)){_images.Remove(item.ObjectId);_widths.Remove(item.ObjectId);_sourceErrors[item.ObjectId]="项目自有副本不可用："+e.Message+"（未回退原外链/缓存）";new RAWSelectionAssistant.Core.Services.FileLogService().Error("画布自有副本预览失败 "+item.ObjectId,e);}}
                continue;
            }
            if(item.LibraryId==Guid.Empty&&item.AssetId is null&&!string.IsNullOrEmpty(item.ContentHash))
            {if(!revalidate&&_images.ContainsKey(item.ObjectId))continue;try{var bitmap=await Task.Run(()=>CanvasPixelRenderer.ReadSource(item,token),token);if(Current(generation,document,token)){_images[item.ObjectId]=bitmap;_sourceErrors.Remove(item.ObjectId);}}catch(Exception error)when(error is IOException or InvalidDataException or NotSupportedException){_images.Remove(item.ObjectId);_sourceErrors[item.ObjectId]=error.Message;}continue;}
            var requested = (int)Math.Clamp(Math.Ceiling(item.Width * _zoom / item.CropRect.Width / 256) * 256, 256, 4096);
            if (_loading.Contains((item.ObjectId,generation)) || _widths.GetValueOrDefault(item.ObjectId) >= requested) continue;
            _loading.Add((item.ObjectId,generation));
            try
            {
                var resolvedPath = ResolveSource is null ? item.SourcePath : await ResolveSource(item);
                if(generation!=_previewGeneration||!ReferenceEquals(document,Editor.Document))continue;
                if (resolvedPath is null) { _images.Remove(item.ObjectId); _widths.Remove(item.ObjectId); continue; }
                var result = await _provider.GetAsync(new(resolvedPath, AssetPreviewPurpose.Canvas, AssetPreviewQuality.High, requested,
                    File.Exists(resolvedPath) ? AssetThumbnailState.Available : AssetThumbnailState.Offline, item.AssetId, item.ContentHash),token);
                if (result.Bitmap is null && !_images.ContainsKey(item.ObjectId))
                    foreach (var width in Enumerable.Range(1,16).Select(value=>value*256).OrderByDescending(value=>value))
                    {
                        result = await _provider.GetAsync(new(item.SourcePath, AssetPreviewPurpose.Canvas, AssetPreviewQuality.High, width, AssetThumbnailState.Offline, item.AssetId, item.ContentHash),token);
                        if (result.Bitmap is not null) break;
                    }
                if(result.Bitmap is null&&!File.Exists(item.SourcePath))
                    foreach(var purpose in new[]{AssetPreviewPurpose.ViewerPreview,AssetPreviewPurpose.QuickLoupe})
                    {
                        result=await _provider.GetAsync(new(item.SourcePath,purpose,AssetPreviewQuality.High,purpose==AssetPreviewPurpose.QuickLoupe?1600:2048,AssetThumbnailState.Offline,item.AssetId,item.ContentHash),token);
                        if(result.Bitmap is not null)break;
                    }
                if(generation!=_previewGeneration||!ReferenceEquals(document,Editor.Document))continue;
                if (result.Bitmap is { } bitmap) { _images[item.ObjectId] = bitmap; _widths[item.ObjectId] = requested; }
                TrimPreviews(item.ObjectId);
            }
            catch (Exception exception) when (exception is IOException or NotSupportedException or ArgumentException) { }
            finally { _loading.Remove((item.ObjectId,generation)); }
        }
        InvalidateVisual();
        }
        finally { if(ReferenceEquals(_previewCancellation,cancellation))_previewCancellation=null; }
    }
    private void TrimPreviews(Guid keep)
    {
        while(_images.Count>1&&(_images.Count>128||_images.Values.Sum(image=>(long)image.PixelWidth*image.PixelHeight*4)>192L*1024*1024))
        {var remove=_images.Keys.First(id=>id!=keep);_images.Remove(remove);_widths.Remove(remove);}
    }
    private Brush Brush(string resource, Color fallback) => TryFindResource(resource) as Brush ?? new SolidColorBrush(fallback);
    protected override void OnRender(DrawingContext dc)
    {
        var accent = Brush("Brush.Accent", Colors.Turquoise);
        dc.DrawRectangle(Brush("Brush.Background", Color.FromRgb(20,23,27)), null, new Rect(RenderSize));
        dc.PushTransform(new TranslateTransform(_pan.X, _pan.Y)); dc.PushTransform(new ScaleTransform(_zoom,_zoom));
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(34,37,41)),new Pen(Brushes.Gray,1/_zoom),new Rect(0,0,Editor.Document.PixelWidth,Editor.Document.PixelHeight));
        foreach (var item in Editor.Document.Objects.Where(item=>!item.Hidden).OrderBy(item => item.ZIndex))
        {
            dc.PushTransform(new RotateTransform(item.Rotation, item.X+item.Width/2,item.Y+item.Height/2));
            var rect = DisplayRect(item);dc.PushOpacity(item.Opacity??1);
            // Pixel content shares the export/snapshot drawing contract; editor adorners stay outside it.
            var drawing=item with{Rotation=0,Opacity=1};
            if(item.IsBrush&&_gesture=="brush"&&brushLayer==item.ObjectId&&brushPoints.Count>0)drawing=drawing with{BrushStrokes=item.BrushStrokes!.Append(new CanvasBrushStroke(brushPoints.ToArray(),BrushColor,BrushSize,BrushOpacity,BrushHardness)).ToArray()};
            if(CropMode&&Editor.Selection.Contains(item.ObjectId))drawing=drawing with{CropRect=new()};
            _images.TryGetValue(item.ObjectId,out var bitmap);
            if(!item.IsImage||bitmap is not null)CanvasPixelRenderer.DrawCanvasContent(dc,drawing,bitmap);
            else{dc.DrawRectangle(Brush("Brush.Panel",Colors.DimGray),null,rect);DrawLabel(dc,"预览暂不可用",new(item.X+12,item.Y+12));}
            dc.Pop();
            if (Editor.Selection.Contains(item.ObjectId)) dc.DrawRectangle(null,new Pen(accent,1.5/_zoom),rect);
            if (item.Locked) DrawLabel(dc,"已锁定",new(item.X+6,item.Y+6));
            if(_sourceErrors.TryGetValue(item.ObjectId,out var error))DrawLabel(dc,item.PlanningSource is not null?"项目副本不可用 · 请检查来源":"预览不可用",new(item.X+6,item.Y+item.Height-24/_zoom));
            if (item.IsImage && item.PlanningSource is null && !File.Exists(item.SourcePath)) DrawLabel(dc,"离线",new(item.X+6,item.Y+item.Height-24/_zoom));
            if (CropMode && Editor.Selection.Contains(item.ObjectId))
            {
                var crop = PendingCrop.Normalize();
                dc.PushTransform(new ScaleTransform(item.FlipX?-1:1,item.FlipY?-1:1,rect.X+rect.Width/2,rect.Y+rect.Height/2));
                dc.DrawRectangle(null,new Pen(accent,2/_zoom),new(rect.X+crop.X*rect.Width,rect.Y+crop.Y*rect.Height,crop.Width*rect.Width,crop.Height*rect.Height));
                dc.Pop();
            }
            dc.Pop();
        }
        if (Editor.Selected.Count>0 && !CropMode)
        {
            var b=Editor.Bounds(); var pen=new Pen(accent,1/_zoom) { DashStyle=DashStyles.Dash };
            dc.DrawRectangle(null,pen,new(b.X,b.Y,b.Width,b.Height));
            if (Editor.Selected.All(item=>!item.Locked))
            {
                foreach(var corner in Corners(b))dc.DrawRectangle(accent,null,new(corner.X-4/_zoom,corner.Y-4/_zoom,8/_zoom,8/_zoom));
                dc.DrawLine(pen,new(b.X+b.Width/2,b.Y),new(b.X+b.Width/2,b.Y-24/_zoom));
                dc.DrawEllipse(accent,null,new(b.X+b.Width/2,b.Y-24/_zoom),4/_zoom,4/_zoom);
            }
        }
        if (_marquee is { } m) dc.DrawRectangle(null,new Pen(accent,1/_zoom),new(m.X,m.Y,m.Width,m.Height));
        dc.Pop(); dc.Pop();
    }
    private void DrawLabel(DrawingContext dc,string label,Point point)
    {
        var text=new FormattedText(label,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),11/_zoom,Brush("Brush.Text.Secondary",Colors.LightGray),VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawRectangle(Brush("Brush.Surface.Elevated",Colors.DarkSlateGray),null,new(point,new Size(text.Width+8/_zoom,text.Height+4/_zoom))); dc.DrawText(text,new(point.X+4/_zoom,point.Y+2/_zoom));
    }
    public CanvasObject? Hit(Point world) => Editor.Document.Objects.Where(item=>!item.Hidden).OrderByDescending(item=>item.ZIndex).FirstOrDefault(item=>
    {
        var inverse=new RotateTransform(-item.Rotation,item.X+item.Width/2,item.Y+item.Height/2).Transform(world);
        return new Rect(item.X,item.Y,item.Width,item.Height).Contains(inverse);
    });
    private Rect DisplayRect(CanvasObject item)=>CropMode&&Editor.Selection.Contains(item.ObjectId)
        ? new(item.X,item.Y+item.Height/2-item.Width*item.SourceHeight/Math.Max(1,item.SourceWidth)/2,item.Width,item.Width*item.SourceHeight/Math.Max(1,item.SourceWidth))
        : new(item.X,item.Y,item.Width,item.Height);
    private Point CropPoint(CanvasObject item,Point world)
    {
        var rect=DisplayRect(item);var point=new RotateTransform(-item.Rotation,item.X+item.Width/2,item.Y+item.Height/2).Transform(world);
        return new(item.FlipX?1-(point.X-rect.X)/rect.Width:(point.X-rect.X)/rect.Width,item.FlipY?1-(point.Y-rect.Y)/rect.Height:(point.Y-rect.Y)/rect.Height);
    }
    private static Point[] Corners(CanvasBounds b)=>[new(b.X,b.Y),new(b.X+b.Width,b.Y),new(b.X,b.Y+b.Height),new(b.X+b.Width,b.Y+b.Height)];
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e); Focus(); var screen=e.GetPosition(this); var world=ScreenToWorld(screen); _start=world; _last=screen;
        if (e.ChangedButton==MouseButton.Right) { var hit=Hit(world); if(hit is not null&&!Editor.Selection.Contains(hit.ObjectId)) Editor.Select(hit.ObjectId); ContextRequested?.Invoke(this,EventArgs.Empty); e.Handled=true; return; }
        if(e.ChangedButton!=MouseButton.Left)return;
        if(_space||Tool=="移动画布") _gesture="pan";
        else if(Tool=="画笔") {if(Editor.Selected.Count!=1||Editor.Selected[0] is not{IsBrush:true,Locked:false,Hidden:false} layer){BrushStatus="请选择可见且未锁定的画笔层";ViewChanged?.Invoke(this,EventArgs.Empty);return;}if(layer.BrushStrokes!.Count>=2000||layer.BrushStrokes.Sum(s=>s.Points.Count)>=100000){BrushStatus="画笔层达到2,000笔/100,000点限制";ViewChanged?.Invoke(this,EventArgs.Empty);return;}brushLayer=layer.ObjectId;brushPoints.Clear();brushPoints.Add(BrushPoint(layer,world));_gesture="brush";}
        else if(Tool=="文本") { Editor.AddText(world.X,world.Y); Tool="选择"; TextEditRequested?.Invoke(this,EventArgs.Empty); e.Handled=true; return; }
        else if(CropMode) _gesture="crop";
        else
        {
            var b=Editor.Bounds();
            var corners=Corners(b);var cornerIndex=Array.FindIndex(corners,corner=>(world-corner).Length<12/_zoom);
            if(Editor.Selected.Count>0&&Editor.Selected.All(o=>!o.Locked)&&cornerIndex>=0){_gesture="resize";_resizeAnchor=corners[3-cornerIndex];_resizeVector=corners[cornerIndex]-_resizeAnchor;}
            else if(Editor.Selected.Count>0&&Editor.Selected.All(o=>!o.Locked)&&(world-new Point(b.X+b.Width/2,b.Y-24/_zoom)).Length<12/_zoom) _gesture="rotate";
            else if(Hit(world) is { } hit)
            {
                if(e.ClickCount==2) { Editor.Select(hit.ObjectId);if(hit.IsText)TextEditRequested?.Invoke(this,EventArgs.Empty);else BeginCrop();e.Handled=true;return; }
                if(!Editor.Selection.Contains(hit.ObjectId)||(Keyboard.Modifiers&ModifierKeys.Shift)!=0)Editor.Select(hit.ObjectId,(Keyboard.Modifiers&ModifierKeys.Shift)!=0);
                _gesture="move";
            }
            else { if((Keyboard.Modifiers&ModifierKeys.Shift)==0)Editor.Select(null);_gesture="marquee"; }
        }
        _rotationTotal=0;_rotationApplied=0;if(_gesture!="brush")Editor.BeginGesture(); CaptureMouse(); e.Handled=true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e); if(!IsMouseCaptured||_gesture is null)return;
        var screen=e.GetPosition(this); var world=ScreenToWorld(screen); var delta=(screen-_last)/_zoom;
        switch(_gesture)
        {
            case "brush":if(Editor.Selected.FirstOrDefault(o=>o.ObjectId==brushLayer) is not{Locked:false,Hidden:false} layer){brushPoints.Clear();_gesture=null;ReleaseMouseCapture();break;}if(brushPoints.Count>=20000||layer.BrushStrokes!.Sum(s=>s.Points.Count)+brushPoints.Count>=100000){BrushStatus="本笔达到20,000点，请松开后继续。";ViewChanged?.Invoke(this,EventArgs.Empty);break;}brushPoints.Add(BrushPoint(layer,world));break;
            case "pan": _isFit=false; _pan+=screen-_last; ViewChanged?.Invoke(this,EventArgs.Empty);break;
            case "move":Editor.Move(delta.X,delta.Y);break;
            case "resize":if((Keyboard.Modifiers&ModifierKeys.Alt)!=0){var resizeBounds=Editor.Bounds();var vectorFree=world-_resizeAnchor;double sx=Math.Max(.02,Math.Abs(vectorFree.X)/Math.Max(1,Math.Abs(_resizeVector.X))),sy=Math.Max(.02,Math.Abs(vectorFree.Y)/Math.Max(1,Math.Abs(_resizeVector.Y)));Editor.Resize(resizeBounds.Width*sx,resizeBounds.Height*sy);_resizeVector=vectorFree;break;}var vector=world-_resizeAnchor;var factor=Math.Max(.02,Vector.Multiply(vector,_resizeVector)/Math.Max(1,_resizeVector.LengthSquared));Editor.Scale(factor,_resizeAnchor.X,_resizeAnchor.Y);_resizeVector*=factor;break;
            case "rotate":var bounds=Editor.Bounds();var center=WorldToScreen(new(bounds.X+bounds.Width/2,bounds.Y+bounds.Height/2));var from=_last-center;var to=screen-center;_rotationTotal+=Vector.AngleBetween(from,to);var target=(Keyboard.Modifiers&ModifierKeys.Shift)!=0?Math.Round(_rotationTotal/15)*15:_rotationTotal;Editor.Rotate(target-_rotationApplied);_rotationApplied=target;break;
            case "marquee":_marquee=new(Math.Min(_start.X,world.X),Math.Min(_start.Y,world.Y),Math.Abs(_start.X-world.X),Math.Abs(_start.Y-world.Y));break;
            case "crop": if(Editor.Selected.FirstOrDefault() is { } item){var start=CropPoint(item,_start);var end=CropPoint(item,world);PendingCrop=new CanvasCrop(Math.Min(start.X,end.X),Math.Min(start.Y,end.Y),Math.Abs(start.X-end.X),Math.Abs(start.Y-end.Y)).Normalize();}break;
        }
        _last=screen; InvalidateVisual();e.Handled=true;
    }
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e); if(!IsMouseCaptured)return;
        if(_gesture=="brush"&&brushPoints.Count>0&&Editor.Selected.FirstOrDefault(o=>o.ObjectId==brushLayer) is{Locked:false,Hidden:false}){try{Editor.AddBrushStroke(new(brushPoints.ToArray(),BrushColor,BrushSize,BrushOpacity,BrushHardness));}catch(Exception error)when(error is InvalidDataException or InvalidOperationException){BrushStatus=error.Message;ViewChanged?.Invoke(this,EventArgs.Empty);}finally{brushPoints.Clear();}}
        if(_marquee is { } rect)Editor.Marquee(rect,(Keyboard.Modifiers&ModifierKeys.Shift)!=0);
        _marquee=null;_gesture=null;ReleaseMouseCapture();Editor.EndGesture();InvalidateVisual();SchedulePreviews();e.Handled=true;
    }
    protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e);bool wasBrush=_gesture=="brush";brushPoints.Clear();_gesture=null;_marquee=null;if(!wasBrush)Editor.EndGesture(); }
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        _isFit=false; var p=e.GetPosition(this);var world=ScreenToWorld(p);_zoom=Math.Clamp(_zoom*Math.Pow(1.12,e.Delta/120d),.03,8);_pan=new(p.X-world.X*_zoom,p.Y-world.Y*_zoom);InvalidateVisual();ViewChanged?.Invoke(this,EventArgs.Empty);SchedulePreviews();e.Handled=true;
    }
    public void Fit(bool selection=false)
    {
        _isFit = true; _fitSelection = selection;
        if (ActualWidth <= 0 || ActualHeight <= 0) return; // Loaded can precede the final viewport arrange.
        var bounds = GetFitBounds(selection);
        var before = new { Zoom = _zoom, PanX = _pan.X, PanY = _pan.Y };
        if (Editor.Document.Objects.Count == 0) { _zoom = 1; _pan = new(ActualWidth / 2, ActualHeight / 2); }
        else
        {
            var padding = Math.Min(40, Math.Min(ActualWidth, ActualHeight) / 8);
            _zoom = Math.Min((ActualWidth - 2 * padding) / Math.Max(.001, bounds.Width), (ActualHeight - 2 * padding) / Math.Max(.001, bounds.Height));
            _zoom = Math.Min(8, Math.Max(double.Epsilon, _zoom));
            _pan = new((ActualWidth - bounds.Width * _zoom) / 2 - bounds.X * _zoom, (ActualHeight - bounds.Height * _zoom) / 2 - bounds.Y * _zoom);
        }
        var diagnostic = System.Text.Json.JsonSerializer.Serialize(new { Event = "CanvasFit", Utc = DateTimeOffset.UtcNow, Before = before, Zoom = _zoom, PanX = _pan.X, PanY = _pan.Y, ActualWidth, ActualHeight, Bounds = bounds,
            VisibleTopLeft = WorldToScreen(new(bounds.X, bounds.Y)), VisibleBottomRight = WorldToScreen(new(bounds.X + bounds.Width, bounds.Y + bounds.Height)), Dpi = VisualTreeHelper.GetDpi(this).DpiScaleX });
        System.Diagnostics.Trace.WriteLine(diagnostic);
        // Opt-in readback of the actual button operation, with no input injection or periodic observer.
        if (Environment.GetEnvironmentVariable("PIXEL_TART_FIT_DIAGNOSTICS") is { Length: > 0 } diagnosticPath)
            try { System.IO.File.AppendAllText(diagnosticPath, diagnostic + Environment.NewLine); } catch (System.IO.IOException) { } catch (UnauthorizedAccessException) { }
        InvalidateVisual(); ViewChanged?.Invoke(this, EventArgs.Empty); SchedulePreviews();
    }
    public CanvasBounds GetFitBounds(bool selection = false)
    {
        var objects = (selection ? Editor.Selected : Editor.Document.Objects).ToArray();
        if (objects.Length == 0) return new(0, 0, 1, 1);
        var points = objects.SelectMany(item =>
        {
            var radians = item.Rotation * Math.PI / 180; var c = Math.Cos(radians); var s = Math.Sin(radians);
            var cx = item.X + item.Width / 2; var cy = item.Y + item.Height / 2;
            return new[] { (-.5,-.5), (.5,-.5), (.5,.5), (-.5,.5) }.Select(p => new Point(cx + item.Width*p.Item1*c - item.Height*p.Item2*s, cy + item.Width*p.Item1*s + item.Height*p.Item2*c));
        }).ToArray();
        return new(points.Min(p=>p.X), points.Min(p=>p.Y), points.Max(p=>p.X)-points.Min(p=>p.X), points.Max(p=>p.Y)-points.Min(p=>p.Y));
    }
    public void ActualSize() { _isFit=false; _zoom=1;InvalidateVisual();ViewChanged?.Invoke(this,EventArgs.Empty);SchedulePreviews(); }
    public void SetZoom(double zoom) { if(!double.IsFinite(zoom)) return; _isFit=false; _zoom=Math.Clamp(zoom,.03,8); InvalidateVisual(); ViewChanged?.Invoke(this,EventArgs.Empty); SchedulePreviews(); }
    private static CanvasBrushPoint BrushPoint(CanvasObject layer,Point world){var center=new Point(layer.X+layer.Width/2,layer.Y+layer.Height/2);var angle=-layer.Rotation*Math.PI/180;double dx=world.X-center.X,dy=world.Y-center.Y;return new(Math.Clamp((dx*Math.Cos(angle)-dy*Math.Sin(angle)+layer.Width/2)/layer.Width,0,1),Math.Clamp((dx*Math.Sin(angle)+dy*Math.Cos(angle)+layer.Height/2)/layer.Height,0,1));}
    public void BeginCrop() { if(Editor.Selected.Count!=1||Editor.Selected[0].Locked||!Editor.Selected[0].IsImage)return;CropMode=true;PendingCrop=Editor.Selected[0].CropRect;ViewChanged?.Invoke(this,EventArgs.Empty);InvalidateVisual(); }
    public void FinishCrop(bool apply) { if(!CropMode)return;if(apply)Editor.Crop(PendingCrop);CropMode=false;ViewChanged?.Invoke(this,EventArgs.Empty);InvalidateVisual(); }
    protected override void OnKeyUp(KeyEventArgs e) { base.OnKeyUp(e);if(e.Key==Key.Space)_space=false; }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e){base.OnLostKeyboardFocus(e);_space=false;}
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);HandleShortcut(e);
    }
    public void HandleShortcut(KeyEventArgs e)
    {
        var ctrl=(Keyboard.Modifiers&ModifierKeys.Control)!=0;var shift=(Keyboard.Modifiers&ModifierKeys.Shift)!=0;
        if(CropMode&&(e.Key is Key.Enter or Key.Escape)){FinishCrop(e.Key==Key.Enter);e.Handled=true;return;}
        if(e.Key==Key.Space){_space=true;e.Handled=true;return;}
        if(ctrl)switch(e.Key){case Key.A:Editor.SelectAll();break;case Key.C:Editor.Copy();break;case Key.V:Editor.Paste();break;case Key.D:Editor.Duplicate();break;case Key.G:if(shift)Editor.Ungroup();else Editor.Group();break;case Key.Z:if(shift)Editor.Redo();else Editor.Undo();break;case Key.Y:Editor.Redo();break;default:return;}
        else switch(e.Key){case Key.Delete:case Key.Back:Editor.Remove();break;case Key.Left:Editor.Move(shift?-10:-1,0);break;case Key.Right:Editor.Move(shift?10:1,0);break;case Key.Up:Editor.Move(0,shift?-10:-1);break;case Key.Down:Editor.Move(0,shift?10:1);break;case Key.Escape:brushPoints.Clear();_gesture=null;Editor.EndGesture(true);if(IsMouseCaptured)ReleaseMouseCapture();Editor.Select(null);break;default:return;}
        e.Handled=true;
    }
}
