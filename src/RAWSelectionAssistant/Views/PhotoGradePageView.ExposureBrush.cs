using System.Windows;
using System.Windows.Automation.Peers;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;

namespace RAWSelectionAssistant.Views;

public partial class PhotoGradePageView
{
    private sealed record ExposureBrushGesture(ReferenceColorWorkspaceViewModel.ExposureBrushTarget Target,
        object FrameStamp, Rect ImageRect, Size ViewportSize, int PointLimit, List<StudioMaskPoint> Points);

    private ExposureBrushGesture? exposureBrushGesture;
    private bool brushDrawingFeedbackQueued;
    private const string BrushPreviewPending = "请等当前调整的精细预览显示后，再绘制局部曝光。";
    private const string BrushPressPending = "请等当前调整的精细预览显示后重新按下；本笔未应用。";
    private const string BrushPreviewUnavailable = "当前调整的精细预览未完成，本笔未应用。请重试调整或重新打开照片。";
    private const string BrushNeedsSingleView = "请切回调整后的单图预览，再绘制局部曝光。";
    private const string BrushPressNeedsSingleView = "请切回调整后的单图预览，本笔未应用。";

    private void SetBrushFeedback(string? text)
    {
        if (BrushFeedbackText.Text == (text ?? "") && BrushFeedback.Visibility == (text is null ? Visibility.Collapsed : Visibility.Visible)) return;
        BrushFeedbackText.Text = text ?? "";
        BrushFeedback.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        if (text is not null && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            UIElementAutomationPeer.CreatePeerForElement(BrushFeedbackText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void UpdateExposureBrushFeedback()
    {
        if (model is null || model.Editor.LocalCompositeEditingAvailable || activeTool != "画笔") return;
        SynchronizeBrushDrawing();
        if (exposureBrushGesture is { } gesture)
        {
            if (!BrushTargetIsCurrent(gesture) || !BrushGeometryIsCurrent(gesture)) AbortExposureBrush();
            return;
        }

        var target = model.GetExposureBrushTarget(out var reason);
        var count = target?.Node.LocalMask?.Strokes.Count ?? 0;
        if (target is not null && ReadyExposureBrushPreview is null)
        {
            SetBrushFeedback(BrushWaitMessage());
            return;
        }
        SetBrushFeedback(target is null ? reason : count == 0 ? "在照片上拖动画笔，松手应用局部曝光。"
            : $"当前曝光蒙版：{count} 笔。可继续绘制或撤销。");
    }

    private void BeginExposureBrush(Point screen)
    {
        if (model is null || exposureBrushGesture is not null) return;
        var target = model.GetExposureBrushTarget(out var reason);
        if (target is null) { SetBrushFeedback(reason + "本笔未应用。"); return; }
        if (ReadyExposureBrushPreview is not { } stamp) { SetBrushFeedback(BrushWaitMessage(pressed: true)); return; }
        if (ExposureBrushPoint(screen) is not { } point) { SetBrushFeedback("请从照片范围内开始绘制。"); return; }

        var strokes = target.Node.LocalMask?.Strokes;
        var pointLimit = Math.Min(20000, 100000 - (strokes?.Sum(stroke => stroke.Points.Count) ?? 0));
        if (strokes?.Count >= 2000 || pointLimit < 1)
        {
            SetBrushFeedback("曝光蒙版已达到笔迹限制，本笔未应用。");
            return;
        }

        // A stroke belongs to this viewport only after it owns mouse capture. A failed
        // capture must not leave a draft that could be committed by an unrelated mouse-up.
        var gesture = new ExposureBrushGesture(target, stamp, BrushImageRect(), PhotoViewport.RenderSize, pointLimit, [point]);
        panStart = null;
        if (!PhotoViewport.CaptureMouse() || !PhotoViewport.IsMouseCaptured)
        {
            SetBrushFeedback("未能开始绘制，本笔未应用。请重新按下。");
            return;
        }
        if (!BrushTargetIsCurrent(gesture) || !BrushGeometryIsCurrent(gesture))
        {
            PhotoViewport.ReleaseMouseCapture();
            SetBrushFeedback("当前照片或预览已变化，本笔未应用。请重新按下。");
            return;
        }
        exposureBrushGesture = gesture;
        SetBrushFeedback("正在绘制局部曝光。松手应用。");
        DrawMaskOverlay();
    }

    private StudioMaskPoint? ExposureBrushPoint(Point screen) =>
        new Rect(PhotoViewport.RenderSize).Contains(screen) && MaskPosition(screen) is { } point ? new(point.X, point.Y) : null;

    private string BrushWaitMessage(bool pressed = false)
    {
        var editor = model?.Editor;
        if (ViewingMode || editor?.ViewMode is not ("仿色" or "仿色结果") ||
            editor.MatchedImage is not null && editor.EffectiveViewMode == "原片")
            return pressed ? BrushPressNeedsSingleView : BrushNeedsSingleView;
        if (editor.State is TetherReferenceModeViewModel.ProcessingState.Failed or TetherReferenceModeViewModel.ProcessingState.Cancelled ||
            !pressed && editor.IsSettled && editor.ExposureBrushRefinedStamp is null)
            return BrushPreviewUnavailable;
        return pressed ? BrushPressPending : BrushPreviewPending;
    }

    internal object? ReadyExposureBrushPreview =>
        !ViewingMode && IsLoaded && IsVisible && model?.Editor is { } editor &&
        editor.EffectiveViewMode is ("仿色" or "仿色结果") && PhotoViewport.Mode == editor.EffectiveViewMode &&
        ReferenceEquals(PhotoViewport.Original, editor.SourceImage) && PhotoViewport.SourcePixelSize == editor.SourcePixelSize &&
        editor.ExposureBrushRefinedStamp is { } stamp && ReferenceEquals(PhotoViewport.MatchedDrawStamp, stamp) &&
        ReferenceEquals(PhotoViewport.Matched, editor.MatchedImage) && !PhotoViewport.MatchedDrawRect.IsEmpty &&
        PhotoViewport.MatchedDrawRect == BrushImageRect() ? stamp : null;

    private void SynchronizeBrushDrawing()
    {
        if (!TetherReferenceModeViewModel.ExposureBrushCandidateAvailable || model?.Editor is not { } editor) return;
        var stamp = !ViewingMode && editor.EffectiveViewMode is ("仿色" or "仿色结果") &&
            ReferenceEquals(PhotoViewport.Matched, editor.MatchedImage) ? editor.ExposureBrushRefinedStamp : null;
        PhotoViewport.RequestMatchedDraw(stamp, stamp is null ? null : editor.MatchedImage);
    }

    private Rect BrushImageRect() => PhotoViewport.State.ImageRect(new Rect(PhotoViewport.RenderSize));

    private bool BrushTargetIsCurrent(ExposureBrushGesture gesture) =>
        model?.GetExposureBrushTarget(out _) is { } target && ReferenceEquals(target.Target, gesture.Target.Target) &&
        target.VariantId == gesture.Target.VariantId && ReferenceEquals(target.Node, gesture.Target.Node);

    private bool BrushGeometryIsCurrent(ExposureBrushGesture gesture) => ReferenceEquals(ReadyExposureBrushPreview, gesture.FrameStamp) &&
        PhotoViewport.RenderSize == gesture.ViewportSize && BrushImageRect() == gesture.ImageRect;

    private void CheckExposureBrushGeometry()
    {
        if (exposureBrushGesture is { } gesture && !BrushGeometryIsCurrent(gesture)) AbortExposureBrush();
    }

    private void OnExposureBrushPreviewChanged()
    {
        SynchronizeBrushDrawing();
        CheckExposureBrushGeometry();
        QueueBrushDrawingFeedback();
    }

    private void QueueBrushDrawingFeedback()
    {
        if (brushDrawingFeedbackQueued || !TetherReferenceModeViewModel.ExposureBrushCandidateAvailable) return;
        brushDrawingFeedbackQueued = true;
        // Run after WPF processes the image binding and render. Do not update the
        // UI from OnRender, and do not replace a completed-stroke notice.
        _ = Dispatcher.InvokeAsync(() =>
        {
            brushDrawingFeedbackQueued = false;
            SynchronizeBrushDrawing();
            CheckExposureBrushGeometry();
            if (activeTool == "画笔" && exposureBrushGesture is null &&
                (BrushFeedbackText.Text is BrushPreviewPending or BrushPressPending or BrushPreviewUnavailable or BrushNeedsSingleView or BrushPressNeedsSingleView ||
                BrushFeedbackText.Text.EndsWith("松手应用局部曝光。", StringComparison.Ordinal) ||
                BrushFeedbackText.Text.EndsWith("可继续绘制或撤销。", StringComparison.Ordinal)))
                UpdateExposureBrushFeedback();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void MoveExposureBrush(Point screen)
    {
        if (exposureBrushGesture is not { } gesture) return;
        if (!PhotoViewport.IsMouseCaptured || !BrushTargetIsCurrent(gesture) || !BrushGeometryIsCurrent(gesture))
        { AbortExposureBrush(); return; }

        if (ExposureBrushPoint(screen) is not { } point)
        {
            CommitExposureBrush(gesture, atBoundary: true);
            return;
        }
        if (TryAppendBrushPoint(gesture, point)) DrawMaskOverlay();
    }

    private bool EndExposureBrush(Point screen)
    {
        if (exposureBrushGesture is not { } gesture) return false;
        if (!PhotoViewport.IsMouseCaptured || !BrushTargetIsCurrent(gesture) || !BrushGeometryIsCurrent(gesture)) { AbortExposureBrush(); return true; }
        var point = ExposureBrushPoint(screen);
        if (point is not null) TryAppendBrushPoint(gesture, point);
        CommitExposureBrush(gesture, atBoundary: point is null);
        return true;
    }

    private bool TryAppendBrushPoint(ExposureBrushGesture gesture, StudioMaskPoint point)
    {
        var last = gesture.Points[^1];
        if (Math.Abs(last.X - point.X) + Math.Abs(last.Y - point.Y) <= .0001) return false;
        if (gesture.Points.Count >= gesture.PointLimit)
        {
            SetBrushFeedback("已达到本笔长度限制，松手应用已记录的部分。");
            return false;
        }
        gesture.Points.Add(point);
        return true;
    }

    private void CommitExposureBrush(ExposureBrushGesture gesture, bool atBoundary)
    {
        // Retire the draft before WPF raises LostMouseCapture or a property callback.
        ReleaseExposureBrush();
        if (!BrushGeometryIsCurrent(gesture) || model?.ApplyExposureBrushStroke(gesture.Target, gesture.Points.ToArray()) != true)
        {
            SetBrushFeedback("当前照片或图层已变化，本笔未应用。");
            return;
        }
        SetBrushFeedback(atBoundary ? "已应用 1 笔（截至照片边界）。可撤销。" : "已应用 1 笔局部曝光。可撤销。");
    }

    private void AbortExposureBrush()
    {
        if (exposureBrushGesture is null) return;
        ReleaseExposureBrush();
        SetBrushFeedback("画笔操作已取消，本笔未应用。");
    }

    private void ReleaseExposureBrush()
    {
        exposureBrushGesture = null;
        StopMaskOverlay();
        MaskOverlayCanvas.Children.Clear();
        if (PhotoViewport.IsMouseCaptured) PhotoViewport.ReleaseMouseCapture();
    }
}
