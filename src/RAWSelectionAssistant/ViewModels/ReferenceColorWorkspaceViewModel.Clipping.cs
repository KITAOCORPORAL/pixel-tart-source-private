using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class ReferenceColorWorkspaceViewModel
{
    internal async Task<BitmapSource> InspectSrgbClippingAsync(CancellationToken token)
    {
        if (ActiveTarget?.RawDefinition is not { } definition)
            return await Editor.InspectSrgbClippingAsync(token);
        var master = ActiveTarget.LinearRawMaster ?? throw new InvalidOperationException("等待原片解码完成。");
        using var retained = StudioGlobalResources.RetainBuffer(master.Image, (long)master.Image.Rgb32.Length * sizeof(float));
        using var pixels = await RenderProfessionalPreviewAsync(master, definition, 1600, token, "SrgbClippingPreview");
        return await Task.Run(() => StudioQuickExport.ApplyOrientation(
            RawDisplayBitmapAdapter.ToBitmap(SrgbOutputClipping.Inspect(pixels, token)), pixels.Orientation), token);
    }
}

public sealed partial class TetherReferenceModeViewModel
{
    internal async Task<BitmapSource> InspectSrgbClippingAsync(CancellationToken token)
    {
        var source = _source is { PixelWidth: <= 1600, PixelHeight: <= 1600 } native ? native : _interactiveSource;
        if (source is null) throw new InvalidOperationException("等待照片预览就绪。");
        if (IsMatchV4Beta || PostProcessor is not null)
            throw new NotSupportedException("当前引擎不支持曝光滑杆的裁切预览。");
        var stack = AdjustmentStack;
        var look = SelectedLook;
        var film = FilmSettings;
        if (_rawPreviewMaster is { } raw)
        {
            using var retained = StudioGlobalResources.RetainBuffer(raw, (long)raw.Rgb32.Length * sizeof(float));
            return await Task.Run(() =>
            {
                var pipeline = new RawMatchTiff16ProductPipeline(new Core.Services.RawToJpeg.LibRawDecoder());
                using var output = pipeline.Render(raw, look, stack, token: token, film: film).ProcessingPixels!;
                return RawDisplayBitmapAdapter.ToBitmap(SrgbOutputClipping.Inspect(output, token));
            }, token);
        }

        // A newly opened raster with no effects has the same sRGB float result as the identity tool.
        if (stack.Nodes.Count == 0)
            stack = ColorStudioEffectiveState.Resolve(look, stack, film) ?? (look is null
                ? new ColorAdjustmentStack([], ProcessingVersion: 2) : ColorStudioLegacyMigration.Migrate(look).Stack);
        return await Task.Run(() => ColorStudioBitmapRenderer.RenderClippingPreview(source, stack, look, token), token);
    }
}
