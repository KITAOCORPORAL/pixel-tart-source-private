using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace RAWSelectionAssistant.Core.Services.Tethering;

// Read the filesystem identity without waiting for a full image or hashing partial bytes.
// A missing/unsupported identity never prevents ordinary capture, but cannot authorize repair.
internal static class CaptureFileIdentity
{
    [StructLayout(LayoutKind.Sequential)]
    private struct FileIdInfo { public ulong Volume, Low, High; }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int infoClass,
        out FileIdInfo information, uint size);

    internal static string? Read(SafeFileHandle handle)
    {
        const int fileIdInfo = 18;
        if (!OperatingSystem.IsWindows() || !GetFileInformationByHandleEx(handle, fileIdInfo,
            out var id, (uint)Marshal.SizeOf<FileIdInfo>()) || (id.Low == 0 && id.High == 0)) return null;
        return $"{id.Volume:X16}:{id.High:X16}{id.Low:X16}";
    }

    internal static string? TryRead(string path)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Read(handle);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { return null; }
    }
}
