using System.Text.Json;
using System.Collections.Concurrent;
using RAWSelectionAssistant.Core.Models;

namespace RAWSelectionAssistant.Core.Services.OnlineSelection;

public sealed class InMemorySelectionWorkspaceStore(SelectionWorkspaceSnapshot? initial = null) : ISelectionWorkspaceStore
{
    private readonly object _sync = new();
    private SelectionWorkspaceSnapshot _snapshot = initial ?? SelectionWorkspaceSnapshot.Empty;

    public Task<SelectionWorkspaceSnapshot> LoadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync) return Task.FromResult(_snapshot);
    }

    public Task SaveAsync(SelectionWorkspaceSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(snapshot);
        lock (_sync) _snapshot = snapshot;
        return Task.CompletedTask;
    }
}

public sealed class JsonSelectionWorkspaceStore : ISelectionWorkspaceStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.General)
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> PathGates = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _gate;

    public JsonSelectionWorkspaceStore(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("需要指定本地工作区文件。", nameof(filePath));
        FilePath = Path.GetFullPath(filePath);
        _gate = PathGates.GetOrAdd(FilePath, static _ => new SemaphoreSlim(1, 1));
    }

    public string FilePath { get; }

    public async Task<SelectionWorkspaceSnapshot> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(FilePath)) return SelectionWorkspaceSnapshot.Empty;
            await using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 32 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var snapshot = await JsonSerializer.DeserializeAsync<SelectionWorkspaceSnapshot>(stream, SerializerOptions, cancellationToken).ConfigureAwait(false);
            if (snapshot is null || snapshot.Projects is null || snapshot.Assets is null || snapshot.Rules is null || snapshot.FinalResults is null)
                throw new InvalidDataException("在线选片工作区数据损坏，原文件已保留且未写入。");
            return snapshot;
        }
        catch (JsonException)
        {
            throw new InvalidDataException("在线选片工作区数据损坏，原文件已保留且未写入。");
        }
        finally { _gate.Release(); }
    }

    // A reader may still hold the previous snapshot, and external scanners can briefly
    // deny deletion on Windows. Retry only the atomic publication, never directory
    // creation, serialization or durable staging, and leave the old file untouched.
    private static readonly int[] PublicationRetryDelaysMs = [25, 50, 75, 100, 125, 150, 150];

    private async Task PublishSnapshotAsync(string temporaryPath, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                File.Move(temporaryPath, FilePath, overwrite: true);
                return;
            }
            catch (Exception error) when (attempt < PublicationRetryDelaysMs.Length &&
                IsRetryablePublicationFailure(error))
            {
                await Task.Delay(PublicationRetryDelaysMs[attempt], cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static bool IsRetryablePublicationFailure(Exception error) =>
        OperatingSystem.IsWindows() && (error is IOException or UnauthorizedAccessException) &&
        ((error.HResult & 0xFFFF) is 5 or 32 or 33);

    public async Task SaveAsync(SelectionWorkspaceSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var directory = Path.GetDirectoryName(FilePath) ?? throw new InvalidOperationException("工作区文件目录无效。");
        var temporaryPath = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var ownsTemporaryFile = false;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(directory);
            await using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 32 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                ownsTemporaryFile = true;
                await JsonSerializer.SerializeAsync(stream, snapshot, SerializerOptions, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            await PublishSnapshotAsync(temporaryPath, cancellationToken).ConfigureAwait(false);
            ownsTemporaryFile = false;
        }
        finally
        {
            if (ownsTemporaryFile)
            {
                try { File.Delete(temporaryPath); } catch { /* 保留正式快照，不让清理异常覆盖主结果。 */ }
            }
            _gate.Release();
        }
    }
}
