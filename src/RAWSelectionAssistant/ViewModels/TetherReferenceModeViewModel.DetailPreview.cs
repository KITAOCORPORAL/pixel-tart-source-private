using System.Windows;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class TetherReferenceModeViewModel
{
    private bool _rawDetailRequested;
    private BitmapSource? _fullRawDisplay;
    private CancellationTokenSource? _detailRequest;
    public Task DetailPreviewWork { get; private set; } = Task.CompletedTask;
    public Size SourcePixelSize => IndependentRawMode && !IndependentRawSize.IsEmpty ? IndependentRawSize : _frozenRawMaster is { } raw ? new(raw.Width, raw.Height)
        : _source is { } image ? new(image.PixelWidth, image.PixelHeight) : Size.Empty;
    public bool IsDetailPreviewRequested => _rawDetailRequested;
    private long _detailGeneration;
    public void RequestPreviewZoom(double zoom, double dpiScale = 1) => _ = SetPreviewZoomAsync(zoom, dpiScale);
    public Task SetPreviewZoomAsync(double zoom, double dpiScale = 1)
    {
        if (_frozenRawMaster is not { } master || _rawPreviewMaster is null ||
            !double.IsFinite(zoom) || zoom <= 0 || !double.IsFinite(dpiScale) || dpiScale <= 0)
            return Task.CompletedTask;
        // Preserve physical sample demand, independently of Fit or explicit zoom UI.
        var needsDetail = Math.Max(master.Width, master.Height) * zoom * Math.Max(1, dpiScale) > Math.Max(_rawPreviewMaster.Width, _rawPreviewMaster.Height) * 1.01;
        if (needsDetail == _rawDetailRequested && (_detailRequest is not null ||
            (needsDetail ? _fullRawDisplay is not null && ReferenceEquals(_source, _fullRawDisplay) : ReferenceEquals(_source, _rawProxySource))))
            return DetailPreviewWork;
        return DetailPreviewWork = UpdateRawDisplayAsync(master, needsDetail);
    }
    private async Task UpdateRawDisplayAsync(FrozenRawMaster master, bool needsDetail)
    {
        var generation = ++_detailGeneration;
        _detailRequest?.Cancel();
        // Invalidate a renderer now, not after debounce. A provider may ignore cancellation.
        _render?.Cancel(); Interlocked.Increment(ref _revision);
        _rawDetailRequested = needsDetail;
        using var pending = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _detailRequest = pending;
        bool Current() => !pending.IsCancellationRequested && generation == _detailGeneration &&
            ReferenceEquals(master, _frozenRawMaster) && !_lifetime.IsCancellationRequested;
        if (!needsDetail) RestoreRawProxyDisplay();
        OnPropertyChanged(nameof(IsDetailPreviewRequested));
        try
        {
            await Task.Delay(120, pending.Token);
            var fullDisplay = _fullRawDisplay;
            if (needsDetail && fullDisplay is null)
                fullDisplay = await Task.Run(() => RawDisplayBitmapAdapter.ToBitmap(master.Image.ToVisualRgb24(pending.Token)), pending.Token);
            if (!Current()) return;
            if (needsDetail)
            {
                _fullRawDisplay = fullDisplay;
                if (!ReferenceEquals(_source, fullDisplay))
                { _source = fullDisplay; OnPropertyChanged(nameof(SourceImage)); RaiseViewProperties(); }
            }
            if (!Current()) return; // SourceImage subscribers can switch/stop this request.
            await RenderAsync(pending.Token);
        }
        catch (OperationCanceledException) when (pending.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(_detailRequest, pending))
            {
                _detailRequest = null;
                if (pending.IsCancellationRequested)
                { _rawDetailRequested = false; RestoreRawProxyDisplay(); OnPropertyChanged(nameof(IsDetailPreviewRequested)); }
            }
        }
    }
    private void RestoreRawProxyDisplay()
    {
        _fullRawDisplay = null;
        if (_rawProxySource is { } proxy && !ReferenceEquals(_source, proxy))
        { _source = proxy; OnPropertyChanged(nameof(SourceImage)); RaiseViewProperties(); }
    }
    private HighBitDepthImageBuffer? RawRenderInput(bool interactive) => interactive ? _interactiveRawMaster ?? _rawPreviewMaster
        : _rawDetailRequested ? _frozenRawMaster?.Image ?? _rawPreviewMaster : _rawPreviewMaster;
    private void CancelDetailPreviewRequest()
    {
        ++_detailGeneration;
        var pending = _detailRequest; _detailRequest = null;
        pending?.Cancel();
        _rawDetailRequested = false; RestoreRawProxyDisplay();
        OnPropertyChanged(nameof(IsDetailPreviewRequested));
    }
    private void ResetDetailPreview()
    {
        ++_detailGeneration;
        var pending = _detailRequest; _detailRequest = null;
        pending?.Cancel(); _rawDetailRequested = false; _fullRawDisplay = null;
        OnPropertyChanged(nameof(IsDetailPreviewRequested)); OnPropertyChanged(nameof(SourcePixelSize));
    }
}
