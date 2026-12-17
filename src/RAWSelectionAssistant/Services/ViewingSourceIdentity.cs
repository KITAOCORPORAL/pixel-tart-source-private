using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace RAWSelectionAssistant.Services;

/// <summary>File identity from the same read handle that excludes writers and replacement.</summary>
internal sealed class ViewingSourceLease : IDisposable
{
    internal readonly record struct Stamp(string Path, long Length, long Write, long Change, uint Volume, ulong FileId);
    internal sealed record NavigationProof(Stamp File, long Usn, string Sha256);
    public FileStream Stream { get; }
    public Stamp? Identity { get; }

    public ViewingSourceLease(string path) : this(path, false) { }

    private ViewingSourceLease(string path, bool synchronous)
    {
        Stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, synchronous ? 1 : 1024 * 1024,
            FileOptions.SequentialScan | (synchronous ? FileOptions.None : FileOptions.Asynchronous));
        try { Identity = Read(path, Stream.SafeFileHandle, Stream.Length, synchronous); }
        catch { Stream.Dispose(); throw; }
    }

    // Only the navigation caller may supply a prior proof. The result is never serialized.
    // Use a synchronous handle for DeviceIoControl, entirely on the worker thread.
    internal static (string Hash, NavigationProof? Proof) VerifyRaw(string path, NavigationProof? prior, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var lease = new ViewingSourceLease(path, true);
        var usn = lease.ReadUsn();
        token.ThrowIfCancellationRequested();
        if (usn > 0 && prior is not null && prior.Usn == usn && lease.Identity == prior.File)
        {
            using var hit = StudioPreviewDiagnostics.Measure("RawNavigationProofHit");
            return (prior.Sha256, prior);
        }

        using var timing = StudioPreviewDiagnostics.Measure("RawIdentityFullRead");
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var bytes = ArrayPool<byte>.Shared.Rent(256 * 1024);
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                int count = lease.Stream.Read(bytes);
                if (count == 0) break;
                hasher.AppendData(bytes, 0, count);
            }
        }
        finally { ArrayPool<byte>.Shared.Return(bytes, clearArray: true); }
        var hash = Convert.ToHexStringLower(hasher.GetHashAndReset());
        return (hash, usn > 0 && lease.Identity is { } file && lease.ReadUsn() == usn
            ? new NavigationProof(file, usn, hash) : null);
    }

    private static Stamp? Read(string path, SafeFileHandle handle, long length, bool navigation)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var full = Path.GetFullPath(path);
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(full)!);
            if (drive.DriveType != DriveType.Fixed || drive.DriveFormat is not ("NTFS" or "ReFS")) return null;
            if (navigation)
            {
                if (drive.DriveFormat != "NTFS" || full.StartsWith(@"\\", StringComparison.Ordinal)) return null;
                for (string? item = full; item is not null; item = Path.GetDirectoryName(item))
                    if ((File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0) return null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { return null; } // A readable original without a reliable stamp requires a full read.
        if (!GetFileInformationByHandleEx(handle, 0, out Basic b, (uint)Marshal.SizeOf<Basic>()) ||
            !GetFileInformationByHandle(handle, out Info i) || b.Change <= 0) return null;
        ulong fileId = ((ulong)i.IndexHigh << 32) | i.IndexLow;
        if (navigation && (fileId == 0 || i.Volume == 0 || i.Links != 1 || b.Write <= 0)) return null;
        return new(full, length, b.Write, b.Change, i.Volume, fileId);
    }

    private long ReadUsn()
    {
        if (Identity is not { } file) return 0;
        const uint ReadFileUsnData = 0x000900eb; // FSCTL_READ_FILE_USN_DATA, USN_RECORD_V2 only
        byte[] record = new byte[1024];
        if (!DeviceIoControl(Stream.SafeFileHandle, ReadFileUsnData, IntPtr.Zero, 0, record, (uint)record.Length,
            out uint size, IntPtr.Zero) || size < 60 || size > record.Length ||
            BinaryPrimitives.ReadUInt32LittleEndian(record) != size ||
            BinaryPrimitives.ReadUInt16LittleEndian(record.AsSpan(4)) != 2 ||
            BinaryPrimitives.ReadUInt64LittleEndian(record.AsSpan(8)) != file.FileId) return 0;
        return BinaryPrimitives.ReadInt64LittleEndian(record.AsSpan(24));
    }

    [StructLayout(LayoutKind.Sequential)] struct Basic { public long Creation, Access, Write, Change; public uint Attributes; }
    [StructLayout(LayoutKind.Sequential)] struct Info
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int kind, out Basic info, uint bytes);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle, out Info info);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool DeviceIoControl(SafeFileHandle handle, uint code, IntPtr input, uint inputBytes,
        [Out] byte[] output, uint outputBytes, out uint bytes, IntPtr overlapped);
    public void Dispose() => Stream.Dispose();
}
