using RAWSelectionAssistant.Core.Services.Projects;
namespace RAWSelectionAssistant.ViewModels;
public sealed partial class TetherReferenceModeViewModel
{
    // Existing display-sRGB compositor only. Linear documents and independent RAW without local editing remain gated.
    public bool LocalCompositeEditingAvailable
    {
        get
        {
#if WHOLE_APP_DIAGNOSTIC
            return true;
#else
            return !ReadOnlyTarget&&!LinearDocumentEditing&&(!IndependentRawMode||RawLocalEditing)&&SelectedAdjustmentNode is {Type:ColorStudioNodeType.BasicTone or ColorStudioNodeType.WhiteBalance or ColorStudioNodeType.ColorBalance or ColorStudioNodeType.Levels or ColorStudioNodeType.Curve or ColorStudioNodeType.Details or ColorStudioNodeType.SkinTone or ColorStudioNodeType.Preset or ColorStudioNodeType.GraphMix};
#endif
        }
    }

    public double SelectedLayerOpacity{get=>SelectedAdjustmentNode?.Opacity??1;set{if(!LocalCompositeEditingAvailable||!double.IsFinite(value))return;if(SelectedAdjustmentNode is {} node)ChangeStack(nodes=>nodes.Select(n=>n.Id==node.Id?n with{CompositeVersion=Math.Max(1,n.CompositeVersion),Opacity=Math.Clamp(value,0,1)}:n).ToArray());OnPropertyChanged();}}
    public StudioLayerBlend SelectedLayerBlend{get=>SelectedAdjustmentNode?.Blend??StudioLayerBlend.Normal;set{if(!LocalCompositeEditingAvailable||!LayerBlendModes.Contains(value))return;if(SelectedAdjustmentNode is {} node)ChangeStack(nodes=>nodes.Select(n=>n.Id==node.Id?n with{CompositeVersion=(int)value>=3?2:Math.Max(1,n.CompositeVersion),Blend=value}:n).ToArray());OnPropertyChanged();}}
    public IReadOnlyList<StudioLayerBlend> LayerBlendModes
    {
        get
        {
#if WHOLE_APP_DIAGNOSTIC
            if(SelectedAdjustmentNode?.Type!=ColorStudioNodeType.GraphMix)return [StudioLayerBlend.Normal,StudioLayerBlend.Multiply,StudioLayerBlend.Screen,StudioLayerBlend.Darken,StudioLayerBlend.Lighten,StudioLayerBlend.Overlay,StudioLayerBlend.SoftLight,StudioLayerBlend.Color,StudioLayerBlend.Luminosity];
#endif
            return [StudioLayerBlend.Normal,StudioLayerBlend.Multiply,StudioLayerBlend.Screen,StudioLayerBlend.Darken,StudioLayerBlend.Lighten];
        }
    }
    public void AddMaskStroke(StudioMaskStroke stroke)
    {
        if(!LocalCompositeEditingAvailable)return;
        if(SelectedAdjustmentNode is not {} selected||!SelectedNodeEditable){StatusText="请选择可编辑图层，锁定层不能绘制蒙版。";return;}
        AppendMaskStroke(selected, stroke);
    }

    // This opt-in uses the existing display-sRGB V1 stroke and never enables the full layer controls.
    internal static bool ExposureBrushCandidateAvailable =>
#if EXPOSURE_BRUSH_CANDIDATE
        true;
#else
        false;
#endif
    internal bool IsCandidateExposureNode(ColorAdjustmentStackNode? node) =>
        ExposureBrushCandidateAvailable && !ReadOnlyTarget && !RawLocalEditing && !IndependentRawMode &&
        !LinearDocumentEditing && AdjustmentStack.Graph is null &&
        node is { Type: ColorStudioNodeType.BasicTone, Enabled: true, IsLocked: false, WideToolVersion: 0,
            CompositeVersion: 0 or 1, Blend: StudioLayerBlend.Normal, Opacity: 1 } &&
        (node.LocalMask is null || node.LocalMask is { Version: 1, Inverted: false } mask && mask.Strokes.All(s => !s.Erase)) &&
        node.NumericParameters.TryGetValue("exposure", out var exposure) && double.IsFinite(exposure) && exposure != 0 &&
        node.NumericParameters.All(item => item.Key == "exposure" || item.Value == 0);

    internal bool TryAddExposureBrushStroke(ColorAdjustmentStackNode expected, IReadOnlyList<StudioMaskPoint> points) =>
        ReferenceEquals(SelectedAdjustmentNode, expected) && IsCandidateExposureNode(expected) &&
        AppendMaskStroke(expected, CreateExposureBrushStroke(points));

    internal static StudioMaskStroke CreateExposureBrushStroke(IReadOnlyList<StudioMaskPoint> points) =>
        new(points, Radius: .08, Feather: .5, Flow: .5, Density: 1);

    private bool AppendMaskStroke(ColorAdjustmentStackNode selected, StudioMaskStroke stroke)
    {
        var mask = selected.LocalMask ?? new StudioLocalMask([]);
        if (mask.Strokes.Count >= 2000 || mask.Strokes.Sum(s => s.Points.Count) + stroke.Points.Count > 100000)
        {
            StatusText = "蒙版已达到 2,000 笔或 100,000 点限制，本笔未应用。";
            return !ReadOnlyTarget&&!LinearDocumentEditing&&(!IndependentRawMode||RawLocalEditing)&&SelectedAdjustmentNode is {Type:ColorStudioNodeType.BasicTone or ColorStudioNodeType.WhiteBalance or ColorStudioNodeType.ColorBalance or ColorStudioNodeType.Levels or ColorStudioNodeType.Curve or ColorStudioNodeType.Details or ColorStudioNodeType.SkinTone or ColorStudioNodeType.Preset or ColorStudioNodeType.GraphMix};
        }
        var changed = mask with { Strokes = mask.Strokes.Append(stroke.Freeze()).ToArray() };
        ChangeStack(nodes => nodes.Select(n => n.Id == selected.Id
            ? n with { CompositeVersion = Math.Max(1, n.CompositeVersion), LocalMask = changed } : n).ToArray());
        return AdjustmentStack.Nodes.FirstOrDefault(n => n.Id == selected.Id)?.LocalMask?.Strokes.Count == changed.Strokes.Count;
    }
    public void ClearLocalMask(){if(!LocalCompositeEditingAvailable)return;if(SelectedAdjustmentNode is {} node)ChangeStack(nodes=>nodes.Select(n=>n.Id==node.Id?n with{CompositeVersion=Math.Max(1,n.CompositeVersion),LocalMask=new StudioLocalMask([])}:n).ToArray());}
    public void InvertLocalMask(){if(!LocalCompositeEditingAvailable)return;if(SelectedAdjustmentNode is {} node)ChangeStack(nodes=>nodes.Select(n=>n.Id==node.Id?n with{CompositeVersion=Math.Max(1,n.CompositeVersion),LocalMask=(node.LocalMask??new StudioLocalMask([])) with{Inverted=!(node.LocalMask?.Inverted??false)}}:n).ToArray());}
    public void RemoveLocalMask(){if(!LocalCompositeEditingAvailable)return;if(SelectedAdjustmentNode is {} node)ChangeStack(nodes=>nodes.Select(n=>n.Id==node.Id?n with{CompositeVersion=Math.Max(1,n.CompositeVersion),LocalMask=null}:n).ToArray());}
}
