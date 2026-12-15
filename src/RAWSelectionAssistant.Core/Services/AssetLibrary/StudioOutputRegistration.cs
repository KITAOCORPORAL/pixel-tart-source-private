using Microsoft.Data.Sqlite;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Projects;
namespace RAWSelectionAssistant.Core.Services.AssetLibrary;

public sealed partial class SqliteAssetLibraryRepository
{
    // ExportId identifies a derivative, including when two recipes produce identical bytes.
    // Do not feed derivatives through original-file content de-duplication.
    public async Task<Guid> RegisterStudioOutputAsync(AssetLibraryContainerDescriptor library, Guid project, Guid sourceId,
        Guid exportId, Guid versionId, string sourceHash, string output, CancellationToken token=default)
    {
        if (library.LibraryId==Guid.Empty || project==Guid.Empty || sourceId==Guid.Empty || versionId==Guid.Empty ||
            !string.Equals(Path.GetFullPath(library.DatabasePath),Path.GetFullPath(DatabasePath),StringComparison.OrdinalIgnoreCase) || !File.Exists(DatabasePath))
            throw new InvalidDataException("无法确认成片的目标素材库。");
        output=Path.GetFullPath(output);
        await using var guard=new FileStream(output,FileMode.Open,FileAccess.Read,FileShare.Read);
        var receipt=await ReadVerifiedStudioOutputAsync(output,token).ConfigureAwait(false);
        if (receipt.ExportId!=exportId || receipt.ExportId==sourceId || receipt.LibraryId!=library.LibraryId || receipt.AssetId!=sourceId || receipt.ExportProjectId!=project ||
            receipt.EditVersionId!=versionId || !string.Equals(receipt.SourceHash,sourceHash,StringComparison.OrdinalIgnoreCase) || receipt.RecipeSnapshot is null)
            throw new InvalidDataException("项目、原片或变体与导出清单不一致。");
        await InitializeAsync(token).ConfigureAwait(false);
        await using var connection=await _database.OpenConnectionAsync(write:true,token).ConfigureAwait(false);
        await using var transaction=(SqliteTransaction)await connection.BeginTransactionAsync(token).ConfigureAwait(false);
        await using var check=connection.CreateCommand();check.Transaction=transaction;
        check.CommandText="""
            SELECT COUNT(*) FROM AssetItems a JOIN ProjectAssetLinks l ON a.AssetId=l.AssetId
            WHERE l.ProjectId=$project AND a.AssetId=$source AND a.IsArchived=0
              AND (a.ContentHash IS NULL OR a.ContentHash=$hash COLLATE NOCASE) AND a.NormalizedSourcePath<>$path;
            """;
        check.Parameters.AddWithValue("$project",project.ToString("D"));check.Parameters.AddWithValue("$source",sourceId.ToString("D"));
        check.Parameters.AddWithValue("$hash",sourceHash);check.Parameters.AddWithValue("$path",NormalizePath(output));
        if (Convert.ToInt64(await check.ExecuteScalarAsync(token).ConfigureAwait(false))!=1) throw new InvalidDataException("原片不属于这个项目，未写入图库。");
        check.Parameters.AddWithValue("$id",receipt.ExportId.ToString("D"));
        check.CommandText="""
            SELECT a.AssetId,a.NormalizedSourcePath,a.ContentHash,a.IsArchived,l.Role
            FROM AssetItems a LEFT JOIN ProjectAssetLinks l ON a.AssetId=l.AssetId AND l.ProjectId=$project
            WHERE a.AssetId=$id OR a.NormalizedSourcePath=$path;
            """;
        await using(var rows=await check.ExecuteReaderAsync(token).ConfigureAwait(false))
        {
            if (await rows.ReadAsync(token).ConfigureAwait(false))
            {
                if (rows.GetGuid(0)!=receipt.ExportId || rows.GetString(1)!=NormalizePath(output) || rows.IsDBNull(2) ||
                    !rows.GetString(2).Equals(receipt.OutputHash,StringComparison.OrdinalIgnoreCase) || rows.GetBoolean(3) ||
                    rows.IsDBNull(4) || rows.GetString(4)!="StudioExport" || await rows.ReadAsync(token).ConfigureAwait(false))
                    throw new IOException("成片路径已由其他素材使用，保留原记录。");
                return receipt.ExportId;
            }
        }
        await UpsertAssetAsync(connection,transaction,receipt.ExportId,output,NormalizePath(output),"",new FileInfo(output),new AssetImportRequest(output),null,receipt.OutputHash,token).ConfigureAwait(false);
        check.CommandText="""
            INSERT INTO ProjectAssetLinks(ProjectId,AssetId,Role,AddedAtUtc) VALUES($project,$id,'StudioExport',$time);
            INSERT INTO AssetWorkflowMetadata(AssetId,AssetOrigin,WorkflowStatus) VALUES($id,$origin,'Retouched');
            """;
        check.Parameters.AddWithValue("$time",receipt.CompletedAt.ToString("O"));
        check.Parameters.AddWithValue("$origin",$"StudioExport/{sourceId:D}/{versionId:D}");
        await check.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        await transaction.CommitAsync(token).ConfigureAwait(false);
        return receipt.ExportId;
    }

    public static async Task<StudioExportReceipt> ReadVerifiedStudioOutputAsync(string path,CancellationToken token=default)
    {
        var output=Path.GetFullPath(path);var manifest=output+".kitao-export.json";
        ManagedExportFiles.RejectLinks(output);ManagedExportFiles.RejectLinks(manifest);
        var receipt=await ExportRecovery.ReadAsync(manifest,token).ConfigureAwait(false);
        if (receipt.ExportId==Guid.Empty || receipt.CompletionState!="Completed" || receipt.OutputPath!=output || receipt.SourceHash is not {Length:64}
            || receipt.RecipeSnapshot is null || receipt.EditVersionId==Guid.Empty || receipt.ExportProjectId==Guid.Empty)
            throw new InvalidDataException("无法核验导出收据。");
        ManagedExportFiles.Validate(receipt,output);
        if (await ExportRecovery.HashAsync(output,token).ConfigureAwait(false)!=receipt.OutputHash) throw new IOException("导出后成片已改变。");
        return receipt;
    }
}
