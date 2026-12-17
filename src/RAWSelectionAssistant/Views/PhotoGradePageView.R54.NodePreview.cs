using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;
namespace RAWSelectionAssistant.Views;
public partial class PhotoGradePageView
{
    private ColorStudioImageViewport? r54PreviewViewport;
    private Border? r54PreviewNotice;
    private ReferenceColorWorkspaceViewModel? r54PreviewOwner;
    private ReferenceColorWorkspaceViewModel.NodeInspection? r54Inspection;
    private StudioNodeGraphView? r54PreviewGraph;
    private CancellationTokenSource? r54PreviewStop,r54TileStop;
    private long r54PreviewGeneration,r54TileGeneration;
    private IDisposable? r54ProxyCharge;
    private readonly List<IDisposable> r54TileCharges=[];
    private Size r54InspectionSize;
    private BitmapSource? r54NodeProxy;
    internal Guid? R54PreviewNodeId{get;private set;}
    internal Task R54NodePreviewWork{get;private set;}=Task.CompletedTask;
    internal Task R54NodeDetailWork{get;private set;}=Task.CompletedTask;
    internal ColorStudioImageViewport? R54NodeViewport=>r54PreviewViewport;
    private void AttachR54NodePreview(ReferenceColorWorkspaceViewModel owner,StudioNodeGraphView graph)
    {
        DetachR54NodePreview();r54PreviewOwner=owner;r54PreviewGraph=graph;
        PropertyChangedEventManager.AddHandler(owner,R54PreviewOwnerChanged,string.Empty);
        PropertyChangedEventManager.AddHandler(owner.Editor,R54PreviewEditorChanged,string.Empty);
        graph.NodePreviewRequested+=R54NodePreviewRequested;
        if(r54PreviewViewport is null)
        {
            r54PreviewViewport=new ColorStudioImageViewport{Margin=new Thickness(12),IsHitTestVisible=false,Visibility=Visibility.Collapsed};
            ViewerArea.Children.Add(r54PreviewViewport);Panel.SetZIndex(r54PreviewViewport,80);
            r54PreviewNotice=new Border{Background=new SolidColorBrush(Color.FromArgb(230,28,40,38)),Padding=new Thickness(12,6,12,6),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(16),Visibility=Visibility.Collapsed,IsHitTestVisible=false};
            ViewerArea.Children.Add(r54PreviewNotice);Panel.SetZIndex(r54PreviewNotice,81);
            PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape&&R54PreviewNodeId is not null){ClearR54NodePreview();e.Handled=true;}};
        }
        ClearR54NodePreview();
    }
    private void R54NodePreviewRequested(Guid? id)=>ShowR54NodePreview(id);
    private void DetachR54NodePreview()
    {
        ClearR54NodePreview();
        if(r54PreviewGraph is not null)r54PreviewGraph.NodePreviewRequested-=R54NodePreviewRequested;
        if(r54PreviewOwner is {} owner)
        {PropertyChangedEventManager.RemoveHandler(owner,R54PreviewOwnerChanged,string.Empty);PropertyChangedEventManager.RemoveHandler(owner.Editor,R54PreviewEditorChanged,string.Empty);}
        r54PreviewGraph=null;r54PreviewOwner=null;
    }
    private void R54PreviewOwnerChanged(object? sender,PropertyChangedEventArgs e)
    {
        if(R54PreviewNodeId is null)return;
        if(r54Inspection?.IsCurrent!=true||e.PropertyName is nameof(ReferenceColorWorkspaceViewModel.ActiveTarget) or nameof(ReferenceColorWorkspaceViewModel.IsLoading))ClearR54NodePreview();
    }
    private void R54PreviewEditorChanged(object? sender,PropertyChangedEventArgs e)
    {
        if(R54PreviewNodeId is not null&&(r54Inspection?.IsCurrent!=true||e.PropertyName is "SelectedAdjustmentNode" or "AdjustmentStack"))ClearR54NodePreview();
    }
    internal bool ShowR54NodePreview(Guid? id)
    {
        ClearR54NodePreview();var owner=r54PreviewOwner;
        if(id is not Guid node||owner is null)return false;
        ReferenceColorWorkspaceViewModel.NodeInspection? inspection;
        try{inspection=owner.InspectNode(node);}catch(Exception e)when(e is IOException or InvalidOperationException or ArgumentException or NotSupportedException){return false;}
        if(inspection is null)return false;
        r54Inspection=inspection;R54PreviewNodeId=node;r54InspectionSize=inspection.Size;
        if(r54PreviewViewport is null){inspection.Dispose();r54Inspection=null;R54PreviewNodeId=null;return false;}
        r54PreviewViewport.SourcePixelSize=inspection.Size;r54PreviewViewport.Mode="仿色结果";
        r54PreviewViewport.DisplayColorEnabled=PhotoViewport.DisplayColorEnabled;r54PreviewViewport.ManualDisplayProfile=PhotoViewport.ManualDisplayProfile;
        var name=owner.Editor.AdjustmentNodes.First(n=>n.Id==node).Name;
        if(owner.LayerThumbnailWork.IsCompletedSuccessfully && owner.LayerThumbnailFailure is null && owner.LayerThumbnailContext?.Outputs.GetValueOrDefault(node) is {} proxy)
        {try{PresentNodeProxy(proxy);}catch(InvalidOperationException){inspection.Dispose();r54Inspection=null;R54PreviewNodeId=null;return false;}}
        r54PreviewNotice!.Visibility=Visibility.Visible;
        NodeNotice(name+(r54NodeProxy is null ? " · 正在生成节点代理，暂时保留最终画面" : " · 正在更新浏览代理"));
        r54PreviewStop=new();var token=r54PreviewStop.Token;var generation=r54PreviewGeneration;
        R54NodePreviewWork=RefineAsync();return true;
        async Task RefineAsync()
        {
            try
            {
                var image=await inspection.RenderAsync(1600,null,token);
                if(!NodePreviewCurrent(inspection,generation,token))return;
                PresentNodeProxy(image);NodeNotice(name+" · 清晰代理 "+image.PixelWidth+"×"+image.PixelHeight);
                RequestR54NodeDetail();
            }
            catch(OperationCanceledException){}
            catch(Exception e)when(e is IOException or InvalidOperationException or ArgumentException or NotSupportedException)
            {if(NodePreviewCurrent(inspection,generation,token))NodeNotice(name+" · 精绘未完成，保留代理："+e.Message);}
        }
    }
    private bool NodePreviewCurrent(ReferenceColorWorkspaceViewModel.NodeInspection inspection,long generation,CancellationToken token)=>
        !token.IsCancellationRequested&&generation==r54PreviewGeneration&&ReferenceEquals(inspection,r54Inspection)&&inspection.IsCurrent;
    private void NodeNotice(string text)
    {if(r54PreviewNotice is not null)r54PreviewNotice.Child=new TextBlock{Text="临时节点 · "+text+" · 不影响配方或导出 · Esc恢复",Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap};}
    private void PresentNodeProxy(BitmapSource image)
    {
        var charge=StudioGlobalResources.ReserveWork(checked((long)image.PixelWidth*image.PixelHeight*4));
        r54ProxyCharge?.Dispose();r54ProxyCharge=charge;r54NodeProxy=image;
        r54PreviewViewport!.Original=image;r54PreviewViewport.Matched=image;
        r54PreviewViewport.Configure();r54PreviewViewport.State.Follow(PhotoViewport.State);r54PreviewViewport.Visibility=Visibility.Visible;
    }
    internal void RequestR54NodeDetail()
    {
        if(r54Inspection is not {} inspection||r54PreviewViewport is null||R54PreviewNodeId is null)return;
        r54PreviewViewport.State.Follow(PhotoViewport.State);
        r54TileStop?.Cancel();r54TileStop?.Dispose();r54TileStop=new();var token=r54TileStop.Token;
        long generation=r54PreviewGeneration,tileGeneration=++r54TileGeneration;
        r54PreviewViewport.Tiles=null;r54PreviewViewport.DetailOriginal=null;r54PreviewViewport.DetailMatched=null;r54PreviewViewport.DetailRegion=Rect.Empty;foreach(var held in r54TileCharges)held.Dispose();r54TileCharges.Clear();
        if(r54NodeProxy is not {} proxy||PhotoViewport.State.Zoom*VisualTreeHelper.GetDpi(PhotoViewport).DpiScaleX<=Math.Max(proxy.PixelWidth/r54InspectionSize.Width,proxy.PixelHeight/r54InspectionSize.Height)*1.01)return;
        var visible=PhotoViewport.VisibleSourceRegion();if(visible.IsEmpty)return;
        int left=Math.Clamp((int)Math.Floor(visible.Left),0,(int)inspection.Size.Width-1),top=Math.Clamp((int)Math.Floor(visible.Top),0,(int)inspection.Size.Height-1);
        int right=Math.Clamp((int)Math.Ceiling(visible.Right),left+1,(int)inspection.Size.Width),bottom=Math.Clamp((int)Math.Ceiling(visible.Bottom),top+1,(int)inspection.Size.Height);
        R54NodeDetailWork=BuildTilesAsync();
        async Task BuildTilesAsync()
        {
            var tiles=new List<StudioDetailTile>();long bytes=0;
            try
            {
                await Task.Delay(100,token);
                bool managed=r54PreviewViewport.DisplayColorEnabled;
                if(managed&&(long)(right-left)*(bottom-top)>2*1024*1024){NodeNotice("ICC视口超过2MP细节预算，保留代理；放大后按需更新");return;}
                int side=managed?Math.Max(right-left,bottom-top):512;
                for(int y=top;y<bottom;y+=side)for(int x=left;x<right;x+=side)
                {
                    var region=new Rect(x,y,Math.Min(side,right-x),Math.Min(side,bottom-y));long cost=(long)region.Width*(long)region.Height*4;
                    if(bytes+cost>32L*1024*1024){NodeNotice("视口达到32MiB细节预算，未覆盖区域保留代理");return;}
                    var image=await inspection.RenderAsync(0,region,token);
                    if(!NodePreviewCurrent(inspection,generation,token)||tileGeneration!=r54TileGeneration)return;
                    var held=StudioGlobalResources.ReserveWork(cost);r54TileCharges.Add(held);bytes+=cost;tiles.Add(new(region,image,image));
                    // Display-profile mode uses the existing per-bitmap conversion gate. Keep one current
                    // exact region in that mode, never draw unconverted tiles as calibrated output.
                    if(r54PreviewViewport.DisplayColorEnabled){r54PreviewViewport.DetailOriginal=image;r54PreviewViewport.DetailMatched=image;r54PreviewViewport.DetailRegion=region;r54PreviewViewport.Configure();}
                    else r54PreviewViewport.Tiles=tiles.ToArray();
                    NodeNotice("可见区域原像素 · "+tiles.Count+"块");
                }
            }
            catch(OperationCanceledException){}
            catch(Exception e)when(e is IOException or InvalidOperationException or ArgumentException or NotSupportedException)
            {if(NodePreviewCurrent(inspection,generation,token)&&tileGeneration==r54TileGeneration)NodeNotice("保留代理 · "+e.Message);}
        }
    }
    internal void ClearR54NodePreview()
    {
        R54PreviewNodeId=null;r54PreviewGeneration++;r54TileGeneration++;
        r54PreviewStop?.Cancel();r54PreviewStop?.Dispose();r54PreviewStop=null;
        r54TileStop?.Cancel();r54TileStop?.Dispose();r54TileStop=null;
        r54Inspection?.Dispose();r54Inspection=null;
        if(r54PreviewViewport is not null){r54PreviewViewport.Original=null;r54PreviewViewport.Matched=null;r54PreviewViewport.Tiles=null;r54PreviewViewport.DetailOriginal=null;r54PreviewViewport.DetailMatched=null;r54PreviewViewport.DetailRegion=Rect.Empty;r54PreviewViewport.Visibility=Visibility.Collapsed;r54PreviewViewport.DisplayColorEnabled=false;}
        r54NodeProxy=null;r54ProxyCharge?.Dispose();r54ProxyCharge=null;foreach(var held in r54TileCharges)held.Dispose();r54TileCharges.Clear();
        if(r54PreviewNotice is not null)r54PreviewNotice.Visibility=Visibility.Collapsed;
    }
}
