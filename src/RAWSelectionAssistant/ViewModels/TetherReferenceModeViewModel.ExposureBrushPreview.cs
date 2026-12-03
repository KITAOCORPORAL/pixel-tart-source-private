using System.Text.Json;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class TetherReferenceModeViewModel
{
    private sealed record BrushRenderInput(long RenderRevision, long EditRevision, Guid? EditIdentity, Guid? Asset,
        WeakReference<BitmapSource> Source, ColorAdjustmentStack Stack, ReferenceLook? Look, PixelTartFilmSettings Film,
        ColorStudioMatchEngine Engine, MatchV4ExecutionMode ExecutionMode);

    private sealed record BrushRefinedFrame(BrushRenderInput Input, WeakReference<BitmapSource> Image)
    {
        public object Stamp { get; } = new();
    }

    private BrushRefinedFrame? _brushRefinedFrame;

    // This is a ready-to-draw stamp, not an acknowledgment that a viewport drew it.
    // Neither the stamp nor its provenance keeps old full-size bitmaps alive.
    internal object? ExposureBrushRefinedStamp
    {
        get
        {
            var frame = _brushRefinedFrame;
            return frame is not null && MatchesBrushRenderInput(frame.Input) &&
                   frame.Image.TryGetTarget(out var image) && ReferenceEquals(image, MatchedImage) ? frame.Stamp : null;
        }
    }

    private BrushRenderInput? CaptureBrushRenderInput(long revision, bool interactive, BitmapSource? source,
        ColorAdjustmentStack stack, ReferenceLook? look, PixelTartFilmSettings film)
    {
        if (!ExposureBrushCandidateAvailable || !_allowReferenceManagement || interactive || source is null ||
            IndependentRawMode || _rawPreviewMaster is not null || _presetPreviewNode is not null || _historyTarget is null)
            return null;

        return new(revision, Volatile.Read(ref _scheduledEditRevision), _historyTarget, _assetId,
            new(source), stack, look, film, MatchEngine, MatchV4ExecutionMode);
    }

    private bool MatchesBrushRenderInput(BrushRenderInput input) =>
        input.RenderRevision == Volatile.Read(ref _revision) && input.EditRevision == Volatile.Read(ref _scheduledEditRevision) &&
        input.EditIdentity == _historyTarget && input.Asset == _assetId && Enabled && !IndependentRawMode &&
        _rawPreviewMaster is null && _presetPreviewNode is null &&
        input.Source.TryGetTarget(out var source) && ReferenceEquals(source, _source) &&
        ReferenceEquals(input.Stack, AdjustmentStack) && ReferenceEquals(input.Look, SelectedLook) && input.Film == FilmSettings &&
        input.Engine == MatchEngine && input.ExecutionMode == MatchV4ExecutionMode;

    private void PublishBrushRefinedFrame(BrushRenderInput? input, BitmapSource image, CancellationToken token)
    {
        if (input is null || token.IsCancellationRequested || !MatchesBrushRenderInput(input) || !ReferenceEquals(image, MatchedImage)) return;
        _brushRefinedFrame = new(input, new(image));
        OnPropertyChanged(nameof(ExposureBrushRefinedStamp));
    }

    private void RetireBrushRefinedFrame()
    {
        if (_brushRefinedFrame is null) return;
        _brushRefinedFrame = null;
        OnPropertyChanged(nameof(ExposureBrushRefinedStamp));
    }

    private void AdoptBrushRefinedFrame(TetherReferenceModeViewModel prepared, CancellationToken token)
    {
        if (prepared.ExposureBrushRefinedStamp is null || MatchedImage is not { } image ||
            !ReferenceEquals(image, prepared.MatchedImage) || !ReferenceEquals(_source, prepared._source) ||
            _historyTarget != prepared._historyTarget || _assetId != prepared._assetId ||
            MatchEngine != prepared.MatchEngine || MatchV4ExecutionMode != prepared.MatchV4ExecutionMode ||
            FilmSettings != prepared.FilmSettings ||
            JsonSerializer.Serialize(AdjustmentStack) != JsonSerializer.Serialize(prepared.AdjustmentStack) ||
            JsonSerializer.Serialize(SelectedLook) != JsonSerializer.Serialize(prepared.SelectedLook)) return;

        // Session preparation has already rendered this exact source and recipe. Adopt
        // a new local stamp for the transferred frame without rendering the large JPEG twice.
        var input = CaptureBrushRenderInput(Volatile.Read(ref _revision), false, _source, AdjustmentStack, SelectedLook, FilmSettings);
        PublishBrushRefinedFrame(input, image, token);
    }
}
