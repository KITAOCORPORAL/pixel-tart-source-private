using System.IO;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
namespace RAWSelectionAssistant.ViewModels;
public sealed partial class ReferenceColorWorkspaceViewModel
{
 public IReadOnlyList<string> RgbOutputSpaces{get;}=["sRGB","DisplayP3","AdobeRGB","ProPhotoRGB"];
 private string managedOutputSpace="sRGB";public string ManagedOutputSpace{get=>managedOutputSpace;set{if(RgbOutputSpaces.Contains(value))SetProperty(ref managedOutputSpace,value);}}
 private void NotifyColorState(){if(ActiveTarget?.RawDefinition?.ColorState is{} state){var id=state.Output.Label.Split(' ')[0];if(RgbOutputSpaces.Contains(id))managedOutputSpace=id;}OnPropertyChanged(nameof(ManagedOutputSpace));OnPropertyChanged(nameof(ColorManagementStatus));if(ActiveTarget?.RawDefinition?.ColorState is not null){RawPipelineStatus=ColorManagementStatus;OnPropertyChanged(nameof(RawPipelineStatus));}}
 public string AssignedInputSpace{get;set;}="sRGB";
 public bool ExplicitSdrDisplayColor{get=>Layout.ExplicitSdrDisplayColor;set{Layout=Layout with{ExplicitSdrDisplayColor=value};OnPropertyChanged();ScheduleR53Autosave();}}
 public RgbIccIdentityV1? ManualMonitorProfile=>Layout.ManualMonitorProfile;
 public void SetManualMonitorProfile(string? file){if(file is null){Layout=Layout with{ManualMonitorProfile=null};}else{var profile=RgbIccIdentityV1.FromBytes(File.ReadAllBytes(file),"Manual monitor ICC");using var cms=new LcmsRgbEngine();cms.Validate(profile);Layout=Layout with{ManualMonitorProfile=profile};}OnPropertyChanged(nameof(ManualMonitorProfile));ScheduleR53Autosave();}
 public string ColorManagementStatus=>ActiveTarget?.RawDefinition is {} d && LinearGraphV8.IsActive(d)?$"PV8 · {LinearSpaceName(d.LocalEdits!.Stack.WorkingSpace)} · 输入 {d.ColorState!.Input.Label} → 输出 {d.ColorState.Output.Label}":ActiveTarget?.RawDefinition?.ColorState is{} s?$"颜色变体 V{s.Version} · {s.InputPolicy} · 输入 {s.Input.Sha256[..8]} → 编辑 {(s.Version==2?"线性ProPhoto D50":"encoded sRGB·V1")} → 输出 {s.Output.Label}":"兼容颜色路径 · 未迁移；创建颜色变体后才执行显式 ICC 转换";
    public Task CreateManagedColorVariantAsync(bool assign=false, bool linearWide=false) =>
        CreateColorVariantCoreAsync(assign, linearWide, forCrop:false);
    private async Task<Guid?> CreateColorVariantCoreAsync(bool assign, bool linearWide, bool forCrop)
    {
        if (_disposed || IsLoading || IsExporting || IsInstantGenerating) return null;
        var active=ActiveTarget;
        // A failed legacy WIC preview can be recovered only if no other photo is active.
        var target=active ?? FailedTarget;
        if (target is null || active is not null && Editor.ReadOnlyTarget)
        { StatusText="请先打开可编辑的 RGB 照片。"; return null; }
        if (RawMatchTiff16ProductPipeline.IsRaw(target.Path))
        { StatusText="RAW 由相机输入配置解码。请选择线性 PV8 变体。"; return null; }
        if (target.RawDefinition is {} d && (d.InstantFilm is not null || LinearGraphV8.IsActive(d)
            || d.SrgbExposure is not null || d.ColorState?.Version==2 && !linearWide))
        { StatusText="请从原始 RGB 版本创建。保留现有线性图、显影及曝光处理。"; return null; }
        var revision=Volatile.Read(ref _activationRevision);
        await StopComparisonAsync();
        if (_disposed || IsLoading || IsExporting || IsInstantGenerating || revision!=Volatile.Read(ref _activationRevision)
            || !ReferenceEquals(active,ActiveTarget) || !ReferenceEquals(target,ActiveTarget??FailedTarget)) return null;
        var edits=active is null ? new ColorAdjustmentStack([]) : Editor.AdjustmentStack;
        if (edits.Nodes.Any(n=>!ProfessionalRawLocalRenderer.Supports(n.Type)))
        { StatusText="当前配方包含不支持的参考匹配或空间节点。原变体已保留。"; return null; }
        if (forCrop && (Editor.SelectedLook is not null || Editor.FilmSettings.Enabled))
        { StatusText="请保留当前仿色或胶片版本，从原始 RGB 版本裁剪。"; return null; }
        var previous=target.RawDefinition;
        var version=target.ActiveEditVersionId;
        var oldInput=target.RawInput; var oldMaster=target.LinearRawMaster;
        var oldLook=target.AppliedLookSnapshot; var oldStack=target.ColorAdjustmentStackSnapshot; var oldFilm=target.FilmSettingsSnapshot;
        var output=forCrop ? "sRGB" : ManagedOutputSpace; var assigned=AssignedInputSpace;
        using var pin=StudioGlobalResources.Pin(target.MasterResourceOwner,"Master");
        _instantCancellation?.Dispose(); _instantCancellation=new(); var token=_instantCancellation.Token;
        Guid? creating=null;
        ProfessionalRawMaster? prepared=null;
        IsInstantGenerating=true; InstantChanged();
        void CheckCurrent()
        {
            token.ThrowIfCancellationRequested();
            if (_disposed || IsLoading || IsExporting || revision!=Volatile.Read(ref _activationRevision)
                || !ReferenceEquals(active,ActiveTarget) || !ReferenceEquals(target,ActiveTarget??FailedTarget)
                || target.ActiveEditVersionId!=version || target.RawDefinition!=previous
                || forCrop && (Editor.SelectedLook is not null || Editor.FilmSettings.Enabled)
                || active is not null && (Editor.ReadOnlyTarget || !ReferenceEquals(edits,Editor.AdjustmentStack)))
                throw new OperationCanceledException(token);
        }
        try
        {
            StatusText="正在核验照片和输入 ICC…";
            if (!await ValidateTargetIdentityAsync(target,token)) throw new IOException(target.Error);
            CheckCurrent();
            var path=target.Path;
            using var cms=new LcmsRgbEngine();
            var (input,policy)=assign ? (cms.StandardProfile(assigned),"AssignExplicitProfile")
                : await Task.Run(()=>DocumentColorWorkflowV1.InspectInput(path,cms),token);
            CheckCurrent();
            if (policy=="UntaggedExplicitSrgb" && !_dialogs.Confirm("照片未嵌入 ICC。是否按 sRGB 解释并记录到新变体？","未标记 RGB 输入"))
            { StatusText="已取消创建，原变体保持不变。"; return null; }
            var state=new DocumentColorStateV1(input,cms.StandardProfile(linearWide?"LinearProPhotoD50V2":"sRGB"),
                cms.StandardProfile(output),policy,Version:linearWide?2:1).Validate();
            var next=(InstantFilmJpegInput.Definition with { RenderedInputVersion=2, Geometry=forCrop ? new ProfessionalRawGeometry(Version:2) : previous?.Geometry,
                LocalEdits=edits.Nodes.Count==0 ? null : new(edits.DeepClone(),2), ColorState=state }).Validate();
            // Decode once. Explicit photo import rejects transparent pixels in the same pass.
            prepared=await DocumentColorWorkflowV1.ReadAsync(path,next,token,requireOpaque:true);
            CheckCurrent();
            var ready=await PrepareProfessionalPreviewAsync(target,prepared,next,token);
            CheckCurrent();
            target.SourceHash??=target.ObservedSourceHash;
            if (active is not null)
            {
                Editor.CopyCurrentLookTo([target]); CaptureEditVersion(target);
                oldLook=target.AppliedLookSnapshot; oldStack=target.ColorAdjustmentStackSnapshot; oldFilm=target.FilmSettingsSnapshot;
            }
            CancelRawLocalPreview(); CancelTargetThumbnail(target.Id); Editor.StopProcessing();
            creating=Guid.NewGuid(); target.ActiveEditVersionId=creating;
            target.RawDefinition=next; target.LinearRawMaster=prepared; target.RawInput=prepared.Contract;
            target.AppliedLookSnapshot=null; target.ColorAdjustmentStackSnapshot=null; target.FilmSettingsSnapshot=null;
            CaptureEditVersion(target);
            target.EditVersions[^1]=target.EditVersions[^1] with { Name=forCrop ? "裁切 · ICC" : linearWide?"ICC · 线性 ProPhoto D50":"ICC · sRGB",
                OriginVersionId=version, OriginIdentity=StudioVersionRepository.Identity(target.LibraryId,target.AssetId,target.SourceHash!) };
            await PresentProfessionalPreviewAsync(target,ready,revision,token);
            if (ReferenceEquals(FailedTarget,target)) FailedTarget=null;
            NotifyR53Variants(); ScheduleR53Autosave();
            StatusText=$"已另建 ICC 变体，输出 {output}。原版本保持不变。";
            return creating;
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or InvalidOperationException or ArgumentException
            or NotSupportedException or InvalidDataException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            if (creating is Guid id && target.ActiveEditVersionId==id)
            {
                target.ActiveEditVersionId=version; target.RawDefinition=previous; target.RawInput=oldInput;
                target.LinearRawMaster=_disposed ? null : oldMaster;
                target.AppliedLookSnapshot=oldLook; target.ColorAdjustmentStackSnapshot=oldStack; target.FilmSettingsSnapshot=oldFilm;
                if (target.EditVersions.FirstOrDefault(v=>v.Id==id) is {} added) target.EditVersions.Remove(added);
                if (!_disposed && ReferenceEquals(ActiveTarget,target)) await ActivateTargetAsync(target);
            }
            if (!_disposed && ReferenceEquals(active,ActiveTarget) && e is not OperationCanceledException)
                StatusText="未创建颜色管理变体，原版本已保留。"+e.Message;
            return null;
        }
        finally
        {
            if (creating is null) prepared?.Image.Dispose();
            IsInstantGenerating=false; InstantChanged(); if (!_disposed) UpdateComparisonAvailability();
        }
    }
 public async Task CreateRawWideOutputResearchAsync()
 {
#if WHOLE_APP_DIAGNOSTIC
  if(Environment.GetEnvironmentVariable("KITAO_RAW_WIDE_OUTPUT_RESEARCH")!="1"){StatusText="RAW宽色域研究变体默认关闭。";return;}
  if(ActiveTarget is not{} target||!IsLinearProfessionalRaw||target.RawDefinition is not{} old||old.RawWideOutput is not null||IsLoading||IsExporting||Editor.ReadOnlyTarget)return;
  try{if(old.LocalEdits?.Stack.Nodes.Count>0){StatusText="请从未加显示后局部层的RAW基础变体建立宽色域研究版本。";return;}using var cms=new LcmsRgbEngine();var state=new DocumentColorStateV1(cms.StandardProfile("LibRawProPhotoD65LinearV1"),cms.StandardProfile("LinearProPhotoD50V2"),cms.StandardProfile(ManagedOutputSpace),"Embedded",Version:2).Validate();var definition=old with{RawWideOutput=new(),ColorState=state,LocalEdits=null};definition.Validate();var master=target.LinearRawMaster??await _professionalDecoder.DecodeAsync(target.Path,old);var converted=await Task.Run(()=>RawWideOutputV1.ConvertMaster(master,definition));Editor.CopyCurrentLookTo([target]);CaptureEditVersion(target);await CreateR53VariantAsync(false);target.RawDefinition=definition;target.LinearRawMaster=converted;target.RawInput=converted.Contract;CaptureEditVersion(target);await ActivateTargetAsync(target);ScheduleR53Autosave();StatusText="已创建RAW宽色域研究变体；前端已截断信息不会恢复。";}catch(Exception error)when(error is IOException or InvalidOperationException or ArgumentException or NotSupportedException){StatusText="未创建RAW宽域变体："+error.Message;}
#endif
 }
 public async Task CreateToneV2VariantAsync(){if(!LocalOutputEditing||ActiveTarget?.RawDefinition?.ColorState?.Version!=2||Editor.ReadOnlyTarget)return;await CreateR53VariantAsync(false);var target=ActiveTarget!;var stack=Editor.AdjustmentStack;if(stack.Nodes.Count==0){StatusText="当前没有待升级的线性工具";return;}var next=stack with{Nodes=stack.Nodes.Select(n=>n.WideToolVersion==1?n with{WideToolVersion=2}:n).ToArray()};target.RawDefinition=target.RawDefinition! with{LocalEdits=new(next.DeepClone(),2)};await ActivateTargetAsync(target);CaptureEditVersion(target);ScheduleR53Autosave();StatusText="已另建新版线性工具变体；旧变体保持原结果";}
    public void SetManagedOutputProfile()
    {
        if (IsInstantGenerating || ActiveTarget is not {} target || target.RawDefinition is not {ColorState: {} color} definition
            || !LocalOutputEditing || Editor.ReadOnlyTarget)
        { StatusText="请先建立或切换至可编辑的颜色变体。"; return; }
        try
        {
            using var cms=new LcmsRgbEngine();
            var profile=cms.StandardProfile(ManagedOutputSpace);
            if (profile.Sha256!=color.Output.Sha256)
            {
                var next=(definition with {ColorState=color with {Output=profile}}).Validate();
                RememberRawLocal(target,definition);
                target.RawDefinition=next;
                CaptureEditVersion(target); ScheduleR53Autosave(); NotifyColorState();
            }
            StatusText=$"当前变体导出时将转换并嵌入 {profile.Label}。";
        }
        catch(Exception e) when(e is IOException or InvalidOperationException or ArgumentException or NotSupportedException or InvalidDataException)
        { StatusText="未更改输出配置。"+e.Message; }
    }
}
