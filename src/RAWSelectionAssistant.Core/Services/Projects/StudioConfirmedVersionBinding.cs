namespace RAWSelectionAssistant.Core.Services.Projects;

/// <summary>Frozen render actually sent for customer selection; independent of the live edit catalog.</summary>
public sealed record StudioConfirmedVersionBinding(Guid WorkflowProjectId, Guid StudioTargetId, StudioEditVersion Version)
{
    public void ValidateFor(Guid? workflowId, Guid targetId, Guid? libraryId, Guid? assetId, string? sourceHash)
    {
        if (WorkflowProjectId == Guid.Empty || WorkflowProjectId != workflowId || StudioTargetId == Guid.Empty || StudioTargetId != targetId ||
            Version is null || Version.Id == Guid.Empty || Version.LibraryId != libraryId || Version.AssetId != assetId ||
            libraryId == Guid.Empty || assetId == Guid.Empty || (libraryId.HasValue && !assetId.HasValue) ||
            sourceHash is not { Length: 64 } || !sourceHash.All(Uri.IsHexDigit) ||
            !string.Equals(Version.SourceHash, sourceHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("客户确认的编辑版本与当前项目、照片或素材身份不符。");
        ColorStudioSessionDocument.ValidateEditDefinition(Version);
    }
}
