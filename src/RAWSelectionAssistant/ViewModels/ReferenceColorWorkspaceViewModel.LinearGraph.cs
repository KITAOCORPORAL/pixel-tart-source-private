using System.IO;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Services;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class ReferenceColorWorkspaceViewModel
{
    public static string LinearSpaceName(string space) => space switch
    {
        LinearGraphV8.SRgb => "线性 sRGB · D65",
        LinearGraphV8.Romm => "线性 ProPhoto RGB · D50",
        LinearGraphV8.Ap1 => "ACEScg · AP1 D60",
        _ => throw new ArgumentOutOfRangeException(nameof(space))
    };

    // Create a sibling from the source. Never reinterpret an existing SDR recipe, including a confirmed version.
    public async Task<bool> CreateLinearGraphVariantAsync(string space)
    {
        if (ActiveTarget is not {} target || IsLoading || IsExporting || IsInstantGenerating || _disposed)
        {
            StatusText="请先在暗室打开一张照片，等待载入完成。";
            return false;
        }
        await StopComparisonAsync();
        if (!ReferenceEquals(target,ActiveTarget) || IsLoading || IsExporting || IsInstantGenerating || _disposed) return false;
        var title=LinearSpaceName(space);
        var isRaw=RawMatchTiff16ProductPipeline.IsRaw(target.Path);
        if (!Editor.ReadOnlyTarget) Editor.CopyCurrentLookTo([target]);
        CaptureEditVersion(target);
        var previous=target.RawDefinition;
        var previousId=target.ActiveEditVersionId;
        var revision=Volatile.Read(ref _activationRevision);
        var oldInput=target.RawInput; var oldLook=target.AppliedLookSnapshot;
        var oldStack=target.ColorAdjustmentStackSnapshot; var oldFilm=target.FilmSettingsSnapshot;
        var oldMaster=target.LinearRawMaster;var oldRaw=target.RawMaster;
        using var pin=StudioGlobalResources.Pin(target.MasterResourceOwner,"Master");
        Guid? creating=null;
        ProfessionalRawMaster? preparedMaster=null;
        _instantCancellation?.Dispose(); _instantCancellation=new(); var token=_instantCancellation.Token;
        IsInstantGenerating=true; InstantChanged();
        try
        {
            if(!await ValidateTargetIdentityAsync(target,token)) throw new IOException(target.Error);
            using var cms=new LcmsRgbEngine();
            var (input,policy)=isRaw ? (cms.StandardProfile("LibRawProPhotoD65LinearV1"),"Embedded")
                : DocumentColorWorkflowV1.InspectInput(target.Path,cms);
            if(!isRaw && policy=="UntaggedExplicitSrgb" && !_dialogs.Confirm("照片没有嵌入 ICC。将此副本的输入记录为 sRGB 并新建线性变体？","未标记 RGB 输入")) return false;
            if (!isRaw) await DocumentColorWorkflowV1.RequireOpaqueInputAsync(target.Path,token);
            var color=new DocumentColorStateV1(input,cms.StandardProfile(LinearGraphV8.Romm),cms.StandardProfile(ManagedOutputSpace),policy,Version:2).Validate();
            var stack=new ColorAdjustmentStack([
                new(Guid.NewGuid(),ColorStudioNodeType.BasicTone,"基础调色"){CompositeVersion=1,WideToolVersion=2}],
                WorkingSpace:space,ProcessingVersion:LinearGraphV8.Version);
            ProfessionalRawDefinition basis=isRaw ? new ProfessionalRawDefinition{RawWideOutput=new()}
                : InstantFilmJpegInput.Definition with{RenderedInputVersion=2};
            if (isRaw && previous is {ProcessingVersion:4,WhiteBalance:"CameraGains"})
                basis=basis with{WhiteBalance=previous.WhiteBalance,RedGain=previous.RedGain,GreenGain=previous.GreenGain,BlueGain=previous.BlueGain};
            var next=(basis with{ColorState=color,LocalEdits=new(stack,isRaw?1:2),Geometry=previous?.Geometry}).Validate();
            EnsurePreparedCurrent(target,previous,previousId,revision,token);
            StatusText=$"正在建立 {title} 变体…";
            if (oldMaster!=null && oldMaster.Contract.DecodeKey==next.DecodeKey) preparedMaster=oldMaster;
            else if (isRaw && oldMaster!=null && oldMaster.Contract.DecodeKey==RawWideOutputV1.BaseDefinition(next).DecodeKey)
                preparedMaster=await Task.Run(()=>RawWideOutputV1.ConvertMaster(oldMaster,next,token),token);
            else preparedMaster=await DecodeProfessionalInputAsync(target.Path,next,token);
            var ready=await PrepareProfessionalPreviewAsync(target,preparedMaster,next,token);
            EnsurePreparedCurrent(target,previous,previousId,revision,token);
            CancelRawLocalPreview(); CancelTargetThumbnail(target.Id); Editor.StopProcessing();
            creating=Guid.NewGuid(); target.ActiveEditVersionId=creating;
            target.RawDefinition=next; target.LinearRawMaster=preparedMaster; target.RawMaster=null; target.RawInput=preparedMaster.Contract;
            target.AppliedLookSnapshot=null;target.ColorAdjustmentStackSnapshot=null;target.FilmSettingsSnapshot=null;
            CaptureEditVersion(target);
            target.EditVersions[^1]=target.EditVersions[^1] with{Name=$"PV8 · {title}",OriginVersionId=previousId,
                OriginIdentity=StudioVersionRepository.Identity(target.LibraryId,target.AssetId,target.SourceHash!)};
            await PresentProfessionalPreviewAsync(target,ready,revision,token);
            NotifyR53Variants(); ScheduleR53Autosave();
            StatusText=$"已创建 {title} 变体。可在基础调色、相对白平衡或专业节点中编辑。";
            return true;
        }
        catch(Exception e) when(e is IOException or OperationCanceledException or InvalidOperationException or ArgumentException
            or NotSupportedException or InvalidDataException or RawDecodeException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            if (creating is Guid id && target.ActiveEditVersionId==id)
            {
                target.ActiveEditVersionId=previousId;target.RawDefinition=previous;target.RawInput=oldInput;
                target.RawMaster=_disposed?null:oldRaw;target.LinearRawMaster=_disposed?null:oldMaster;
                target.AppliedLookSnapshot=oldLook;target.ColorAdjustmentStackSnapshot=oldStack;target.FilmSettingsSnapshot=oldFilm;
                if (target.EditVersions.FirstOrDefault(v=>v.Id==id) is {} added) target.EditVersions.Remove(added);
                if (!_disposed && ReferenceEquals(ActiveTarget,target)) await ActivateTargetAsync(target);
            }
            if (!_disposed && ReferenceEquals(ActiveTarget,target)) StatusText=(isRaw?"线性变体需要支持相机增益的 Bayer RAW。":"未建立线性变体。")+e.Message;
            return false;
        }
        finally
        {
            if(creating is null && preparedMaster!=null && !ReferenceEquals(preparedMaster,oldMaster)) preparedMaster.Image.Dispose();
            IsInstantGenerating=false;InstantChanged();if(!_disposed) UpdateComparisonAvailability();
        }
    }
}
