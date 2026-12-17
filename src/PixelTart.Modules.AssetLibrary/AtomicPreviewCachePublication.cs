using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace PixelTart.Modules.AssetLibrary;

/// <summary>Publishes completed cache bytes without replacing an existing entry.</summary>
internal static class AtomicPreviewCachePublication
{
    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle OpenFileHandle(string path, uint access, uint share,
        nint security, uint creation, uint flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int informationClass,
        nint information, uint size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder path, uint length, uint flags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RenameLayout
    {
        public uint ReplaceIfExists;
        public nint RootDirectory;
        public uint FileNameLength;
        public char FirstCharacter;
    }

    // The id only names a newly created temporary file. The final SHA key and
    // no-overwrite publication are always enforced, including when tests call this method.
    internal static void Publish(string directory, string key, Guid publicationId, Action<Stream> encode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(encode);
        if (key.Length != 64 || key.Any(character => !Uri.IsHexDigit(character)))
            throw new ArgumentException("A SHA-256 cache key is required.", nameof(key));
        if (publicationId == Guid.Empty)
            throw new ArgumentException("A unique publication identity is required.", nameof(publicationId));

        directory = Path.GetFullPath(directory);
        Directory.CreateDirectory(directory);
        // Hold the real parent through the rename, including when the cache is on a long path.
        using var parent = OpenFileHandle(directory, 0, 3, 0, 3, 0x02000000, 0);
        if (parent.IsInvalid) ThrowIo("Cannot open the preview cache directory.");
        var canonical = new StringBuilder(32768);
        if (GetFinalPathNameByHandle(parent, canonical, (uint)canonical.Capacity, 0) is 0 or >= 32768)
            ThrowIo("Cannot resolve the preview cache directory.");
        var destination = Path.Combine(canonical.ToString(), key + ".png");
        var temporary = Path.Combine(canonical.ToString(), key + "." + publicationId.ToString("N") + ".tmp");
        // GENERIC_WRITE | DELETE, no sharing, CREATE_NEW. A collision never creates
        // an owner handle, so neither the encoder nor cleanup can touch that file.
        using var owner = OpenFileHandle(temporary, 0x40000000 | 0x00010000, 0, 0, 1, 0x80, 0);
        if (owner.IsInvalid) ThrowIo("Cannot create a unique preview temporary file.");
        var published = false;
        try
        {
            // FileStream disposes only its non-owning wrapper. Keep the creator handle
            // throughout encoding, rename and failure cleanup, so pathname replacement
            // cannot change the file being published or removed.
            using (var streamHandle = new SafeFileHandle(owner.DangerousGetHandle(), ownsHandle: false))
            using (var stream = new FileStream(streamHandle, FileAccess.Write))
            {
                encode(stream);
                stream.Flush(flushToDisk: true);
            }
            RenameWithoutOverwrite(owner, destination);
            published = true;
        }
        finally
        {
            if (!published)
            {
                // FILE_DISPOSITION_INFO addresses only the successfully created handle.
                // A failed cleanup leaves an unexposed .tmp and preserves the original error.
                var information = Marshal.AllocHGlobal(sizeof(int));
                try
                {
                    Marshal.WriteInt32(information, 1);
                    if (!SetFileInformationByHandle(owner, 4, information, sizeof(int)))
                        System.Diagnostics.Trace.TraceWarning("Preview temporary cleanup refused: {0}",
                            Marshal.GetLastWin32Error());
                }
                finally { Marshal.FreeHGlobal(information); }
            }
        }
    }

    private static void RenameWithoutOverwrite(SafeFileHandle owner, string destination)
    {
        // FILE_RENAME_INFO uses a variable UTF-16 filename after its aligned header.
        // ReplaceIfExists remains zero. The same-directory destination is absolute.
        var name = Encoding.Unicode.GetBytes(destination);
        var offset = checked((int)Marshal.OffsetOf<RenameLayout>(nameof(RenameLayout.FirstCharacter)));
        // FileNameLength excludes the trailing UTF-16 NUL required by Win32.
        var size = checked(offset + name.Length + sizeof(char));
        var information = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.Copy(new byte[size], 0, information, size);
            Marshal.WriteInt32(information, checked((int)Marshal.OffsetOf<RenameLayout>(nameof(RenameLayout.FileNameLength))), name.Length);
            Marshal.Copy(name, 0, information + offset, name.Length);
            if (!SetFileInformationByHandle(owner, 3, information, checked((uint)size)))
                ThrowIo("Cannot publish preview without overwriting an existing entry.");
        }
        finally { Marshal.FreeHGlobal(information); }
    }

    private static void ThrowIo(string message)
    {
        var error = Marshal.GetLastWin32Error();
        throw new IOException(message, new Win32Exception(error));
    }
}
