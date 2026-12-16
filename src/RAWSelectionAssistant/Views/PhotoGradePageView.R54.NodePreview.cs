using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.ViewModels;
namespace RAWSelectionAssistant.Views;
public partial class PhotoGradePageView
{
    private Image? r54PreviewImage;private Border? r54PreviewNotice;private ReferenceColorWorkspaceViewModel? r54PreviewOwner;private Guid? r54PreviewTarget,r54PreviewVariant;
    internal Guid? R54PreviewNodeId{get;private set;}
    private void AttachR54NodePreview(ReferenceColorWorkspaceViewModel owner,StudioNodeGraphView graph)
    {
        if(r54PreviewOwner is{} old)PropertyChangedEventManager.RemoveHandler(old,R54PreviewOwnerChanged,string.Empty);
        r54PreviewOwner=owner;PropertyChangedEventManager.AddHandler(owner,R54PreviewOwnerChanged,string.Empty);
        graph.NodePreviewRequested+=id=>ShowR54NodePreview(id);
        if(r54PreviewImage is null)
        {
            r54PreviewImage=new Image{Stretch=Stretch.Uniform,Margin=new Thickness(12),IsHitTestVisible=false,Visibility=Visibility.Collapsed};ViewerArea.Children.Add(r54PreviewImage);Panel.SetZIndex(r54PreviewImage,80);
            r54PreviewNotice=new Border{Background=new SolidColorBrush(Color.FromArgb(230,28,40,38)),Padding=new Thickness(12,6,12,6),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(16),Visibility=Visibility.Collapsed,IsHitTestVisible=false};ViewerArea.Children.Add(r54PreviewNotice);Panel.SetZIndex(r54PreviewNotice,81);
            PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape&&R54PreviewNodeId is not null){ClearR54NodePreview();e.Handled=true;}};
            Unloaded+=(_,_)=>ClearR54NodePreview();IsVisibleChanged+=(_,_)=>{if(!IsVisible)ClearR54NodePreview();};
        }
        ClearR54NodePreview();
    }
    private void R54PreviewOwnerChanged(object? sender,PropertyChangedEventArgs e)
    {
        if(R54PreviewNodeId is null)return;
        if(e.PropertyName is nameof(ReferenceColorWorkspaceViewModel.ActiveTarget) or nameof(ReferenceColorWorkspaceViewModel.IsLoading) or nameof(ReferenceColorWorkspaceViewModel.LayerThumbnailContext)||r54PreviewOwner?.ActiveTarget?.Id!=r54PreviewTarget||r54PreviewOwner?.ActiveTarget?.ActiveEditVersionId!=r54PreviewVariant)ClearR54NodePreview();
    }
    internal bool ShowR54NodePreview(Guid? id)
    {
        ClearR54NodePreview();var owner=r54PreviewOwner;
        if(id is not Guid node||owner?.ActiveTarget is not{} target||owner.IsLoading||!owner.Editor.IsSettled||!owner.LayerThumbnailWork.IsCompletedSuccessfully||owner.LayerThumbnailContext?.Outputs.GetValueOrDefault(node) is not BitmapSource image)return false;
        var selected=owner.Editor.AdjustmentNodes.FirstOrDefault(n=>n.Id==node);if(selected is null)return false;
        R54PreviewNodeId=node;r54PreviewTarget=target.Id;r54PreviewVariant=target.ActiveEditVersionId;r54PreviewImage!.Source=image;r54PreviewImage.Visibility=Visibility.Visible;
        r54PreviewNotice!.Child=new TextBlock{Text=$"临时节点预览 · {selected.Name} · {image.PixelWidth}×{image.PixelHeight} 浏览代理 · 不影响配方或导出 · Esc恢复",Foreground=Brushes.White};r54PreviewNotice.Visibility=Visibility.Visible;return true;
    }
    internal void ClearR54NodePreview()
    {
        R54PreviewNodeId=null;r54PreviewTarget=null;r54PreviewVariant=null;if(r54PreviewImage is not null){r54PreviewImage.Source=null;r54PreviewImage.Visibility=Visibility.Collapsed;}if(r54PreviewNotice is not null)r54PreviewNotice.Visibility=Visibility.Collapsed;
    }
}
