using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.Core.Services.Tasks;
using RAWSelectionAssistant.Core.Services.Tethering;

namespace RAWSelectionAssistant.Core.Services.FileOperations;

// A digest proves content, not ownership. The random stream moves with the NTFS
// file and prevents a recycled file ID or an identical foreign file being adopted.
internal sealed record FilePublicationEvidence(Guid TaskId, Guid PlanId, Guid ItemId, int Sequence,
    string Source, string Destination, string Temporary, string? SourceId, string? FileId,
    string Nonce, long Size, string? Hash, string Stage, bool HasOwnership = false)
{
    internal const string Name = "归片逐文件发布:v1";
    private const string StreamName = ":guangjing-publication-v1";
    private const string UndoPrefix = "publication-owner:v1:";
    internal int CheckpointSequence => checked(-1 - Sequence);

    internal async Task SaveAsync(IPixelTartDatabase db, string stage, CancellationToken token)
    {
        // FULL is scoped to this writer: persist ownership before the filesystem
        // publication, independently of the application's normal WAL policy.
        await using var connection = await db.OpenConnectionAsync(write: true, token).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA synchronous=FULL;";
        await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        command.CommandText = """
            INSERT INTO TaskSteps(Id,TaskId,Sequence,Name,State,Progress,Checkpoint,StartedAt,CompletedAt)
            VALUES($id,$task,$sequence,$name,'Completed',100,$payload,$at,$at)
            ON CONFLICT(TaskId,Sequence) DO UPDATE SET Name=excluded.Name,Checkpoint=excluded.Checkpoint,CompletedAt=excluded.CompletedAt;
            """;
        command.Parameters.AddWithValue("$id", Guid.NewGuid().ToString("D"));
        command.Parameters.AddWithValue("$task", TaskId.ToString("D"));
        command.Parameters.AddWithValue("$sequence", CheckpointSequence);
        command.Parameters.AddWithValue("$name", Name);
        command.Parameters.AddWithValue("$payload", JsonSerializer.Serialize(this with { Stage = stage }));
        command.Parameters.AddWithValue("$at", DateTimeOffset.UtcNow.ToString("O"));
        await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
    }

    internal static async Task<FilePublicationEvidence?> LoadAsync(IPixelTartDatabase db, Guid task, int sequence, CancellationToken token)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken: token).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Checkpoint FROM TaskSteps WHERE TaskId=$task AND Sequence=$sequence AND Name=$name";
        command.Parameters.AddWithValue("$task", task.ToString("D"));
        command.Parameters.AddWithValue("$sequence", checked(-1 - sequence));
        command.Parameters.AddWithValue("$name", Name);
        return await command.ExecuteScalarAsync(token).ConfigureAwait(false) is string json
            ? JsonSerializer.Deserialize<FilePublicationEvidence>(json) : null;
    }

    internal static string? Identity(SafeFileHandle handle) => CaptureFileIdentity.Read(handle);

    internal bool Stamp()
    {
        if (FileId is null) return false; // Unsupported filesystems retain conflict/manual recovery.
        try
        {
            using var stream = new FileStream(Temporary + StreamName, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough);
            var bytes = System.Text.Encoding.UTF8.GetBytes(Nonce);
            stream.Write(bytes);
            stream.Flush(true);
            return true;
        }
        catch (IOException) { } // Ordinary copy still works; automatic adoption fails closed.
        catch (UnauthorizedAccessException) { }
        return false;
    }

    internal bool Owns(string path, SafeFileHandle handle)
    {
        if (!HasOwnership || FileId is null || Identity(handle) != FileId || Nonce is not { Length: 64 }) return false;
        try
        {
            using var stream = new FileStream(path + StreamName, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd() == Nonce;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    internal string UndoPrecondition => UndoPrefix + JsonSerializer.Serialize(this with { Stage = "Verified" });
    internal static bool IsOwnedUndo(string precondition) => precondition.StartsWith(UndoPrefix, StringComparison.Ordinal);

    internal static void DeleteTemporary(FilePublicationEvidence evidence)
    {
        using var handle = CreateFile(evidence.Temporary, 0x80010000, 1, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (handle.IsInvalid || !evidence.Owns(evidence.Temporary, handle)) return;
        var remove = true;
        if (!SetFileInformationByHandle(handle, 4, ref remove, 1))
            throw new IOException("无法清理本任务的临时文件。", Marshal.GetLastWin32Error());
    }

    // Delete by the same locked handle that was verified. No path replacement
    // window between ownership/hash validation and deletion.
    internal static bool DeleteOwned(UndoJournalEntry entry)
    {
        var evidence = JsonSerializer.Deserialize<FilePublicationEvidence>(entry.Preconditions[UndoPrefix.Length..]);
        if (evidence is null || evidence.TaskId != entry.TaskId || evidence.Sequence != entry.Sequence ||
            evidence.Destination != entry.DestinationPath || evidence.Hash != entry.ExpectedCurrentHash || evidence.Size != entry.ExpectedCurrentSize) return false;
        using var handle = CreateFile(entry.DestinationPath, 0x80010000, 1, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (handle.IsInvalid || !evidence.Owns(entry.DestinationPath, handle)) return false;
        using var input = new FileStream(handle, FileAccess.Read);
        if (input.Length != evidence.Size || Convert.ToHexString(SHA256.HashData(input)) != evidence.Hash) return false;
        var remove = true;
        if (!SetFileInformationByHandle(handle, 4, ref remove, 1))
            throw new IOException("无法安全删除已核验的任务输出。", Marshal.GetLastWin32Error());
        return true;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int infoClass, [MarshalAs(UnmanagedType.U1)] ref bool info, uint size);
}
