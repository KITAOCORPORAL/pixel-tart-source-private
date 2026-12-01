using System.Text.Json;
namespace RAWSelectionAssistant.Core.Services.Projects;
public sealed record StudioVersionConflict(StudioVersionCatalog Repository,IReadOnlyList<StudioEditVersion> Local,Guid? LocalSelected,string Reason);
public static class StudioVersionConflictResolution
{
    public static IReadOnlyList<StudioEditVersion> PreserveLocalAsNew(StudioVersionConflict conflict) =>
        PreserveLocalAsNew(conflict, out _);

    public static IReadOnlyList<StudioEditVersion> PreserveLocalAsNew(StudioVersionConflict conflict, out Guid? selectedId)
    {
        var result = conflict.Repository.Versions.ToList();
        selectedId = null;
        foreach (var local in conflict.Local)
        {
            var preserved = result.FirstOrDefault(v => v.Id == local.Id && SameVersion(v, local));
            if (preserved is null)
            {
                var copy = local with
                {
                    IsOriginal = false, IsMain = false, MainExplicit = false,
                    Name = local.Name + " · 本地保留", OriginVersionId = local.Id, OriginIdentity = conflict.Repository.Identity
                };
                preserved = result.FirstOrDefault(v => v.OriginIdentity == copy.OriginIdentity &&
                    v.OriginVersionId == copy.OriginVersionId && v.Name == copy.Name &&
                    SameVersion(v, copy with { Id = v.Id, CreatedAt = v.CreatedAt }));
                if (preserved is null)
                {
                    preserved = copy with { Id = Guid.NewGuid(), CreatedAt = DateTimeOffset.UtcNow };
                    result.Add(preserved);
                }
            }
            if (local.Id == conflict.LocalSelected && !preserved.Archived) selectedId = preserved.Id;
        }
        selectedId ??= result.FirstOrDefault(v => !v.Archived && v.Id == conflict.Repository.SelectedId)?.Id ??
            result.FirstOrDefault(v => !v.Archived)?.Id;
        return result;
    }

    private static bool SameVersion(StudioEditVersion a, StudioEditVersion b) => JsonSerializer.Serialize(a) == JsonSerializer.Serialize(b);
}
