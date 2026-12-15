using RAWSelectionAssistant.Core.Services.AssetLibrary.VisualAnalysis;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class TetherReferenceModeViewModel
{
    /// <summary>Set the existing display-sRGB skin target from the selected node input.
    /// No new skin algorithm or PV8 interpretation is introduced.</summary>
    internal bool TryCompleteSkinSample(VisualRgb24 sample)
    {
        if (ReadOnlyTarget || LinearDocumentEditing || IsLinearGraph ||
            SelectedAdjustmentNode is not { Type: ColorStudioNodeType.SkinTone, IsLocked: false } selected)
            return false;
        var lab = OklabColorSpace.FromSrgb(sample);
        if (lab.Chroma < .015 || lab.L <= .08 || lab.L >= .98)
        {
            StatusText = "取样过暗、接近中性或高光端点，请选择有肤色色度的中间调。";
            return false;
        }
        var hue = (Math.Atan2(lab.B, lab.A) * 180 / Math.PI + 360) % 360;
        var values = new Dictionary<string, double>(selected.NumericParameters)
        {
            ["center_hue"] = hue,
            ["target_hue"] = hue,
            ["target_chroma"] = Math.Min(.3, lab.Chroma),
            ["target_lightness"] = lab.L
        };
        ChangeStack(nodes => nodes.Select(node => node.Id == selected.Id
            ? node with { NumericParameters = values } : node).ToArray());
        IsSampling = false;
        StatusText = "已从节点输入设置肤色范围与目标；三轴均匀度保持不变。";
        return true;
    }
}
