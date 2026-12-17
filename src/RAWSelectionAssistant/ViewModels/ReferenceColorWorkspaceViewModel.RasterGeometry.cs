using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
namespace RAWSelectionAssistant.ViewModels;
public sealed partial class ReferenceColorWorkspaceViewModel
{
 public async Task<bool> EnsureGeometryEditingAsync()
 {
  if (_disposed || IsInstantGenerating || IsLoading || IsExporting || Editor.ReadOnlyTarget || ActiveTarget is not {} target) return false;
  if (LocalOutputEditing) return target.LinearRawMaster is not null;
  if (RawMatchTiff16ProductPipeline.IsRaw(target.Path) || target.RawDefinition is not null) return false;
  // Reuse the identity, ICC, opaque-input and rollback checks of explicit RGB import.
  // A cancelled or superseded request cannot enter crop mode on a different photo.
  var created = await CreateColorVariantCoreAsync(assign:false, linearWide:false, forCrop:true);
  return !_disposed && ReferenceEquals(target, ActiveTarget) && created is not null && target.ActiveEditVersionId == created
      && target.LinearRawMaster is not null && RasterGeometryEditing && !Editor.ReadOnlyTarget
      && target.RawDefinition is { Geometry.Version: 2, ColorState.Version: 1 };
 }
 public void SetOutputStraighten(double degrees){if(!LocalOutputEditing||ActiveTarget?.RawDefinition is not{} d)return;SetRawOutputGeometry((d.Geometry??new()) with{Version=2,StraightenDegrees=Math.Clamp(degrees,-15,15)});}
}
