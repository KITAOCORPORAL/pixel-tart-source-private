using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services.AssetLibrary.VisualAnalysis;

namespace RAWSelectionAssistant.Core.Services.Projects;

// Append only: persisted Version 2 schemes serialize these enum values as integers.
public enum ColorStudioNodeType { ReferenceMatch, ColorRange, Film, TransitionBlend, Preset, Develop, WhiteBalance, BasicTone, ColorBalance, Levels, Curve, Details, SkinTone, GraphMix }

public sealed record ColorAdjustmentStackNode(
    Guid Id,
    ColorStudioNodeType Type,
    string Name,
    bool Enabled = true,
    IReadOnlyDictionary<string, double>? NumericParameters = null,
    IReadOnlyList<VisualRgb24>? Samples = null,
    PixelTartFilmSettings? FilmSettings = null,
    IReadOnlyList<VisualRgb24>? NegativeSamples = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public int CompositeVersion {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public int GraphLabel {get;init;}
    public double Opacity {get;init;}=1;
    public StudioLayerBlend Blend {get;init;}=StudioLayerBlend.Normal;
    public StudioLocalMask? LocalMask {get;init;}
    // Editing permission only; never a processing switch. Locked nodes still render.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public int WideToolVersion{get;init;}
    public bool UserLocked {get;init;}
    public bool SystemLocked {get;init;}
    [System.Text.Json.Serialization.JsonIgnore] public bool IsLocked=>UserLocked||SystemLocked;
    public IReadOnlyDictionary<string, double> NumericParameters { get; init; } = NumericParameters ?? new Dictionary<string, double>();
    public IReadOnlyList<VisualRgb24> Samples { get; init; } = Samples ?? Array.Empty<VisualRgb24>();
    public IReadOnlyList<VisualRgb24> NegativeSamples { get; init; } = NegativeSamples ?? Array.Empty<VisualRgb24>();

    public ColorAdjustmentStackNode Normalize()
    {
        if (Id == Guid.Empty || string.IsNullOrWhiteSpace(Name)) throw new ArgumentException("Color Studio nodes require an id and name.");
        if (!Enum.IsDefined(Type)) throw new ArgumentException("不支持此调整节点类型；请保留方案文件并使用支持该版本的软件打开。");
        if (NumericParameters.Any(item => string.IsNullOrWhiteSpace(item.Key) || !double.IsFinite(item.Value))) throw new ArgumentException("Color Studio node parameters must be finite.");
        if(WideToolVersion is not(0 or 1 or 2))throw new InvalidDataException("Unknown linear tool version");
        if(CompositeVersion is not(0 or 1 or 2)||!double.IsFinite(Opacity)||Opacity<0||Opacity>1||!Enum.IsDefined(Blend)||CompositeVersion<2&&(int)Blend>=3||CompositeVersion==0&&(Opacity!=1||Blend!=StudioLayerBlend.Normal||LocalMask is not null))throw new InvalidDataException("未知图层合成版本/参数，未降级渲染。");
        if(Type==ColorStudioNodeType.GraphMix&&(CompositeVersion==0||WideToolVersion!=0||Blend is not(StudioLayerBlend.Normal or StudioLayerBlend.Multiply or StudioLayerBlend.Screen or StudioLayerBlend.Darken or StudioLayerBlend.Lighten)))throw new InvalidDataException("混合节点需显式合成版本与受支持的模式。");
        if(GraphLabel is <0 or >5)throw new InvalidDataException("节点标签超出范围。");
        FilmSettings?.Validate();
        return this with { Name = Name.Trim(), LocalMask=LocalMask?.Freeze(), NumericParameters = new Dictionary<string, double>(NumericParameters), Samples = Samples.ToArray(), NegativeSamples = NegativeSamples.ToArray() };
    }

    public ColorAdjustmentStackNode AddSample(VisualRgb24 sample) => this with { Samples = [.. Samples, sample] };

    public ColorAdjustmentStackNode AddNegativeSample(VisualRgb24 sample) => this with { NegativeSamples = [.. NegativeSamples, sample] };

    public ColorAdjustmentStackNode RemoveNegativeSampleAt(int index)
    {
        if ((uint)index >= (uint)NegativeSamples.Count) throw new ArgumentOutOfRangeException(nameof(index));
        return this with { NegativeSamples = NegativeSamples.Where((_, position) => position != index).ToArray() };
    }

    public ColorAdjustmentStackNode RemoveSampleAt(int index)
    {
        if ((uint)index >= (uint)Samples.Count) throw new ArgumentOutOfRangeException(nameof(index));
        return this with { Samples = Samples.Where((_, position) => position != index).ToArray() };
    }
}

public sealed record ColorAdjustmentStack(IReadOnlyList<ColorAdjustmentStackNode> Nodes, int Version = 2, string WorkingSpace = "OKLabD65", int ProcessingVersion = 1)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public StudioNodeGraph? Graph {get;init;}
    public ColorAdjustmentStack Normalize()
    {
        if (Version is not(2 or 3) || Version==3&&Graph is null || (ProcessingVersion==LinearGraphV8.Version ? !LinearGraphV8.IsSpace(WorkingSpace) : WorkingSpace!="OKLabD65")) throw new ArgumentException("Unsupported Color Studio stack version.");
        if (ProcessingVersion is not (1 or 2 or LinearGraphV8.Version)) throw new ArgumentException("Unsupported Color Studio processing version.");
        var nodes = (Nodes ?? Array.Empty<ColorAdjustmentStackNode>()).Select(node => node.Normalize()).ToArray();
        if (nodes.Length == 0 || nodes.Select(node => node.Id).Distinct().Count() != nodes.Length) throw new ArgumentException("Color Studio stack must contain unique nodes.");
        if (ProcessingVersion==LinearGraphV8.Version && (nodes.Length>64 || nodes.Any(n=>!LinearGraphV8.Supported(n))))
            throw new InvalidDataException("线性图支持基础影调、相对白平衡、曲线、范围限定与线性混合，最多 64 个节点。");
        if(ProcessingVersion!=LinearGraphV8.Version && nodes.Any(n=>n.NumericParameters.ContainsKey(LinearCurveV1.VersionKey)))
            throw new InvalidDataException("PV8 曲线不能在旧版工作空间中解释。");
        if(nodes.Any(n=>n.Type==ColorStudioNodeType.GraphMix)&&Graph?.Version!=2)throw new InvalidDataException("混合节点必须由版本2节点图解释。");
        return this with { Version=Graph is null?2:3, Nodes = nodes, Graph=Graph?.Freeze(nodes) };
    }

    public ColorAdjustmentStack DeepClone() => Normalize();

    /// <summary>Replace only chosen nodes; preserve each target's unselected nodes and their order.</summary>
    public ColorAdjustmentStack SyncSelectedFrom(ColorAdjustmentStack source, IReadOnlySet<Guid> selectedIds)
    {
        var target = Normalize(); var incoming = source.Normalize();
        if (!LinearGraphV8.Compatible(target,incoming)) throw new NotSupportedException("不能跨线性工作空间同步节点。");
        if(target.Graph?.Version==2||incoming.Graph?.Version==2)throw new NotSupportedException("复杂专业路由请整体应用方案，未按类别压平同步。");
        var selected = incoming.Nodes.Where(node => selectedIds.Contains(node.Id)).Select(node => node.Normalize()).ToArray();
        var replacements = selected.ToDictionary(node => node.Id);
        var existing = target.Nodes.Select(node => replacements.GetValueOrDefault(node.Id, node)).ToList();
        var known = existing.Select(node => node.Id).ToHashSet();
        foreach (var node in selected) if (known.Add(node.Id)) existing.Add(node);
        return (target with { Nodes = existing, Graph=target.Graph?.Reconcile(target.Nodes,existing), ProcessingVersion = Math.Max(target.ProcessingVersion, incoming.ProcessingVersion) }).Normalize();
    }

    /// <summary>Copy selected adjustment categories while preserving the target's other nodes and order.</summary>
    public ColorAdjustmentStack SyncSelectedByTypeFrom(ColorAdjustmentStack source, IReadOnlySet<ColorStudioNodeType> selectedTypes)
    {
        var target = Normalize(); var incoming = source.Normalize();
        if (!LinearGraphV8.Compatible(target,incoming)) throw new NotSupportedException("不能跨线性工作空间同步节点。");
        if(target.Graph?.Version==2||incoming.Graph?.Version==2)throw new NotSupportedException("复杂专业路由请整体应用方案，未按类别压平同步。");
        var selected = incoming.Nodes.Where(node => selectedTypes.Contains(node.Type)).Select(node => node.Normalize()).ToArray();
        if (selected.Length == 0) return target;
        // A category can legitimately contain several color ranges/curves. Replace
        // that category once, as an ordered group, instead of duplicating one id.
        var groups = selected.GroupBy(node => node.Type).ToDictionary(group => group.Key, group => group.ToArray());
        var replaced = new List<ColorAdjustmentStackNode>(target.Nodes.Count + selected.Length);
        var seen = new HashSet<ColorStudioNodeType>();
        foreach (var node in target.Nodes)
        {
            if (groups.TryGetValue(node.Type, out var replacements))
            {
                if (seen.Add(node.Type)) replaced.AddRange(replacements);
            }
            else replaced.Add(node);
        }
        foreach (var group in selected.GroupBy(node => node.Type))
            if (seen.Add(group.Key)) replaced.AddRange(group);
        return (target with { Nodes = replaced, Graph=target.Graph?.Reconcile(target.Nodes,replaced), ProcessingVersion = Math.Max(target.ProcessingVersion, incoming.ProcessingVersion) }).Normalize();
    }
}

public sealed record ColorStudioSchemeV2(Guid Id, string Name, ColorAdjustmentStack Stack, DateTimeOffset UpdatedAtUtc, int Version = 2)
{
    public ColorStudioSchemeV2 Normalize() => this with { Name = string.IsNullOrWhiteSpace(Name) ? throw new ArgumentException("Scheme name is required.") : Name.Trim(), Stack = Stack.Normalize() };
}

public static class ColorStudioLegacyMigration
{
    public static ColorStudioSchemeV2 Migrate(ReferenceLook look, Guid? id = null)
    {
        look = look.Normalize();
        var nodes = new List<ColorAdjustmentStackNode>
        {
            new(Guid.NewGuid(), ColorStudioNodeType.ReferenceMatch, "参考仿色", true, new Dictionary<string, double>
            {
                ["match_strength"] = look.Parameters.MatchStrength, ["tone_strength"] = look.Parameters.ToneStrength,
                ["color_strength"] = look.Parameters.ColorStrength, ["contrast_strength"] = look.Parameters.ContrastStrength,
                ["saturation_strength"] = look.Parameters.SaturationStrength, ["keep_original_tone"] = look.Parameters.KeepOriginalTone ? 1 : 0
                , ["skin_protection"] = look.Parameters.SkinProtection, ["highlight_protection"] = look.Parameters.HighlightProtection,
                ["neutral_protection"] = look.Parameters.NeutralProtection
            })
        };
        if (look.Film is not null) nodes.Add(new(Guid.NewGuid(), ColorStudioNodeType.Film, "胶片", look.Film.Enabled, new Dictionary<string, double>
        {
            ["profile_amount"] = look.Film.ProfileAmount, ["grain_amount"] = look.Film.GrainAmount, ["grain_size"] = look.Film.GrainSize,
            ["halation_amount"] = look.Film.HalationAmount, ["bloom_amount"] = look.Film.BloomAmount, ["vignette_amount"] = look.Film.VignetteAmount
        }, FilmSettings: look.Film));
        return new ColorStudioSchemeV2(id ?? Guid.NewGuid(), look.Name, new ColorAdjustmentStack(nodes), DateTimeOffset.UtcNow).Normalize();
    }
}

public static class ColorStudioSchemeSerializer
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    public static string Serialize(ColorStudioSchemeV2 scheme) => JsonSerializer.Serialize(scheme.Normalize(), Options);
    public static ColorStudioSchemeV2 Deserialize(string json) => (JsonSerializer.Deserialize<ColorStudioSchemeV2>(json, Options) ?? throw new InvalidDataException("Color Studio scheme is empty.")).Normalize();
    public static string ComputeHash(ColorStudioSchemeV2 scheme) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Serialize(scheme))));
}
