using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Tethering;

namespace RAWSelectionAssistant.Core.Services;

// A scan hint only. Neither delivery identity nor undo may use this cache as content evidence.
internal sealed class MediaIndexMetadataCache(IJpegMetadataService reader, bool requireDimensions = true)
{
    private const int Capacity = 8192;
    private readonly Dictionary<string, LinkedListNode<Entry>> _byPath = new(StringComparer.Ordinal);
    private readonly LinkedList<Entry> _recent = new();
    private readonly record struct Stamp(string Id, long Created, long Written, long Changed, long Size);
    private sealed record Entry(string Path, Stamp Stamp, JpegQualityInfo Value);

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicInfo
    {
        public long CreationTime, LastAccessTime, LastWriteTime, ChangeTime;
        public uint Attributes;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int infoClass,
        out BasicInfo information, uint size);

    private static Stamp? Identify(SafeFileHandle handle)
    {
        // FILE_BASIC_INFO.ChangeTime also changes when the original mtime is restored.
        if (CaptureFileIdentity.Read(handle) is not { } id ||
            !GetFileInformationByHandleEx(handle, 0, out var info, (uint)Marshal.SizeOf<BasicInfo>()) || info.ChangeTime <= 0)
            return null;
        return new(id, info.CreationTime, info.LastWriteTime, info.ChangeTime, RandomAccess.GetLength(handle));
    }

    public void Clear()
    {
        lock (_byPath)
        {
            _byPath.Clear();
            _recent.Clear();
        }
    }

    public JpegQualityInfo Read(string path)
    {
        if (!OperatingSystem.IsWindows()) return reader.Read(path);
        SafeFileHandle? handle = null;
        Stamp? stamp;
        try
        {
            // Preserve a stable file object until the reader returns. A busy or unsupported
            // volume uses the previous uncached reader and its normal error reporting.
            handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            stamp = Identify(handle);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            handle?.Dispose();
            return reader.Read(path);
        }
        using (handle)
        {
            if (stamp is null) return reader.Read(path);
            lock (_byPath)
            {
                if (_byPath.TryGetValue(path, out var hit) && hit.Value.Stamp == stamp)
                {
                    _recent.Remove(hit);
                    _recent.AddFirst(hit);
                    return hit.Value.Value.CopyForScan();
                }
            }
            var value = reader.Read(path);
            if (!string.IsNullOrEmpty(value.MetadataReadError) || value.FileSizeBytes != stamp.Value.Size ||
                (requireDimensions && (value.PixelWidth is not > 0 || value.PixelHeight is not > 0))) return value;
            lock (_byPath)
            {
                if (_byPath.Remove(path, out var old)) _recent.Remove(old);
                _byPath.Add(path, _recent.AddFirst(new Entry(path, stamp.Value, value.CopyForScan())));
                if (_byPath.Count > Capacity)
                {
                    _byPath.Remove(_recent.Last!.Value.Path);
                    _recent.RemoveLast();
                }
            }
            return value;
        }
    }
}
