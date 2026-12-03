using System.IO;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class ReferenceColorWorkspaceViewModel
{
    internal const string BrushUnavailable = "此版本不能新画局部蒙版。已有笔迹仍可预览和导出。";

    // Capture the exact node object as well as target and variant. Replacing or editing a
    // node during a drag must not redirect that unfinished stroke to a different recipe.
    internal sealed record ExposureBrushTarget(ReferenceTargetItem Target, Guid VariantId, ColorAdjustmentStackNode Node);

    internal ExposureBrushTarget? GetExposureBrushTarget(out string reason)
    {
        reason = BrushUnavailable;
        if (!TetherReferenceModeViewModel.ExposureBrushCandidateAvailable) return null;

        reason = "请打开 JPEG 的可编辑变体再使用曝光画笔。";
        if (ActiveTarget is not {RawDefinition: null, ActiveEditVersionId: Guid variant} target ||
            Path.GetExtension(target.Path).ToLowerInvariant() is not (".jpg" or ".jpeg") || Editor.ReadOnlyTarget) return null;

        reason = "照片正在处理，请等处理结束后再绘制。";
        if (!PhotoGradeRasterToolsEnabled) return null;

        reason = "请选中可编辑、可见且只调整了曝光的图层。";
        if (Editor.IsPresetPreviewing || Editor.SelectedAdjustmentNode is not { } node || !Editor.IsCandidateExposureNode(node)) return null;

        reason = string.Empty;
        return new(target, variant, node);
    }

    internal bool ApplyExposureBrushStroke(ExposureBrushTarget expected, IReadOnlyList<StudioMaskPoint> points)
    {
        var current = GetExposureBrushTarget(out _);
        return current is not null && ReferenceEquals(current.Target, expected.Target) &&
            current.VariantId == expected.VariantId && ReferenceEquals(current.Node, expected.Node) &&
            Editor.TryAddExposureBrushStroke(expected.Node, points);
    }
}
