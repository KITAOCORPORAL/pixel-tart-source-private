using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;

namespace RAWSelectionAssistant.Views;

public partial class PhotoGradePageView
{
    private Window? clippingWindow;
    private bool clippingHeld;
    private LatestPreviewQueue<ReferenceColorWorkspaceViewModel, BitmapSource>? clippingQueue;

    private void AttachClippingWindow()
    {
        if (!IsLoaded || !IsVisible || model is null || Window.GetWindow(this) is not { } window) return;
        clippingWindow = window;
        window.AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(ExposureAltDown), true);
        window.AddHandler(Keyboard.PreviewKeyUpEvent, new KeyEventHandler(ExposureAltUp), true);
        window.Deactivated += ClippingWindowDeactivated;
        PropertyChangedEventManager.AddHandler(model.Editor, ClippingEditorChanged, string.Empty);
    }

    private void DetachClippingWindow()
    {
        EndClippingPreview();
        if (clippingWindow is not { } window) return;
        window.RemoveHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(ExposureAltDown));
        window.RemoveHandler(Keyboard.PreviewKeyUpEvent, new KeyEventHandler(ExposureAltUp));
        window.Deactivated -= ClippingWindowDeactivated;
        if (model is not null) PropertyChangedEventManager.RemoveHandler(model.Editor, ClippingEditorChanged, string.Empty);
        clippingWindow = null;
    }

    private static bool AtExposureSlider(IInputElement? element)
    {
        for (var item = element as Visual; item is not null; item = VisualTreeHelper.GetParent(item) as Visual)
            if (item is Slider slider) return slider.IsEnabled && slider.IsVisible &&
                AutomationProperties.GetAutomationId(slider) == "CompactStudioSlider-BasicTone-exposure";
        return false;
    }

    private static Key ActualKey(KeyEventArgs e) => e.Key == Key.System ? e.SystemKey : e.Key;
    private void ExposureAltDown(object sender, KeyEventArgs e)
    {
        if (ActualKey(e) is not (Key.LeftAlt or Key.RightAlt))
        {
            if (clippingHeld) EndClippingPreview(); // Leave Alt combinations to the window.
            return;
        }
        if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Windows | ModifierKeys.Shift)) != 0) return;
        if (AtExposureSlider(Keyboard.FocusedElement) || AtExposureSlider(Mouse.DirectlyOver) || AtExposureSlider(Mouse.Captured))
        {
            BeginClippingPreview();
            e.Handled = clippingHeld;
        }
    }

    private void CheckHeldExposureAlt(object? sender, RoutedEventArgs e)
    {
        if (!clippingHeld && Keyboard.Modifiers == ModifierKeys.Alt &&
            (AtExposureSlider(e.OriginalSource as IInputElement) || AtExposureSlider(Mouse.DirectlyOver))) BeginClippingPreview();
    }

    private void ExposureAltUp(object sender, KeyEventArgs e)
    {
        if (!clippingHeld || ActualKey(e) is not (Key.LeftAlt or Key.RightAlt)) return;
        EndClippingPreview();
        e.Handled = true;
    }

    private void ClippingWindowDeactivated(object? sender, EventArgs e) => EndClippingPreview();
    private void ClippingEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!clippingHeld || model is null) return;
        if (e.PropertyName is nameof(TetherReferenceModeViewModel.EditTargetIdentity) or nameof(TetherReferenceModeViewModel.SourceImage))
            EndClippingPreview();
        else if (e.PropertyName is nameof(TetherReferenceModeViewModel.AdjustmentStack) or nameof(TetherReferenceModeViewModel.FilmSettings))
            QueueClippingPreview(model);
    }

    private void BeginClippingPreview()
    {
        if (clippingHeld || model is not { IsLoading: false, IsExporting: false, ActiveTarget: not null } workspace) return;
        clippingHeld = true;
        ClippingLegend.Visibility = Visibility.Visible;
        QueueClippingPreview(workspace);
    }

    private void QueueClippingPreview(ReferenceColorWorkspaceViewModel workspace)
    {
        PhotoViewport.ShowClippingPreview(null);
        ClippingHint.Text = "正在检查 sRGB 输出裁切…";
        clippingQueue ??= new((vm, token) => vm.InspectSrgbClippingAsync(token), (_, vm, image) =>
        {
            if (!clippingHeld || !ReferenceEquals(model, vm)) return;
            PhotoViewport.ShowClippingPreview(image);
            ClippingHint.Text = "sRGB 输出裁切 · 亮端实色，暗端条纹 · 颜色表示到达端点的 RGB 通道";
        }, error => { if (clippingHeld) ClippingHint.Text = "裁切预览不可用：" + error.Message; }, latestOnly: true);
        clippingQueue.Submit(workspace);
    }

    private void EndClippingPreview()
    {
        if (!clippingHeld) return;
        clippingHeld = false;
        clippingQueue?.Invalidate();
        PhotoViewport.ShowClippingPreview(null);
        ClippingLegend.Visibility = Visibility.Collapsed;
    }
}
