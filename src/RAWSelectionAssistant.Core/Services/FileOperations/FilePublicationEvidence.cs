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
        FilePublicationEvidence? evidence;
        try { evidence = JsonSerializer.Deserialize<FilePublicationEvidence>(entry.Preconditions[UndoPrefix.Length..]); }
        catch (JsonException) { return false; }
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

    internal async Task PublishAsync(string destination, string expectedHash, DateTime verifiedModifiedUtc, CancellationToken token)
    {
        // FILE_RENAME_INFO on Windows x64: BOOLEAN/flags at 0, HANDLE at 8,
        // DWORD length at 16, UTF-16 filename at 20. ReplaceIfExists remains FALSE.
        if (!OperatingSystem.IsWindows() || IntPtr.Size != 8 || FileId is null)
            throw new IOException("文件系统无法提供安全发布所需的身份或句柄支持。");
        using var handle = CreateFile(Temporary, 0x80010000, 1, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (handle.IsInvalid) throw new IOException("无法锁定待发布的任务文件。", Marshal.GetLastWin32Error());
        if (Identity(handle) != FileId || HasOwnership && !Owns(Temporary, handle))
            throw new IOException("待发布文件的任务归属已变化。");
        using var input = new FileStream(handle, FileAccess.Read);
        if (input.Length != Size || File.GetLastWriteTimeUtc(handle) != verifiedModifiedUtc ||
            Convert.ToHexString(await SHA256.HashDataAsync(input, token).ConfigureAwait(false)) != expectedHash)
            throw new InvalidDataException("待发布文件内容已变化。");
        // The same handle denies writes and replacement throughout the final hash
        // and rename. ADS is optional for this live attempt; stable file ID is not.
        token.ThrowIfCancellationRequested();
        using var parent = CreateFile(Path.GetDirectoryName(Path.GetFullPath(destination))!, 0, 3,
            IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
        var canonical = new System.Text.StringBuilder(32768);
        if (parent.IsInvalid || GetFinalPathNameByHandle(parent, canonical, (uint)canonical.Capacity, 0) is 0 or >= 32768)
            throw new IOException("无法解析安全发布的目标目录身份。");
        var filename = System.Text.Encoding.Unicode.GetBytes(canonical.ToString().TrimEnd('\\') + "\\" + Path.GetFileName(destination));
        var length = checked(24 + filename.Length);
        var info = Marshal.AllocHGlobal(length);
        try
        {
            Marshal.Copy(new byte[length], 0, info, length);
            Marshal.WriteInt32(info, 16, filename.Length);
            Marshal.Copy(filename, 0, IntPtr.Add(info, 20), filename.Length);
            if (!SetRenameInformation(handle, 3, info, (uint)length))
                throw new IOException("无法无覆盖发布已核验的任务文件。Win32=" + Marshal.GetLastWin32Error());
        }
        finally { Marshal.FreeHGlobal(info); }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int infoClass, [MarshalAs(UnmanagedType.U1)] ref bool info, uint size);
    [DllImport("kernel32.dll", EntryPoint = "SetFileInformationByHandle", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetRenameInformation(SafeFileHandle file, int infoClass, IntPtr info, uint size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, System.Text.StringBuilder path, uint length, uint flags);
}
