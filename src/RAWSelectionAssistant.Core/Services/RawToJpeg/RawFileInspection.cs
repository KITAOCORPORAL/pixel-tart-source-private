using System.Runtime.InteropServices;
using RAWSelectionAssistant.Core.Models;
using Sdcb.LibRaw;

namespace RAWSelectionAssistant.Core.Services.RawToJpeg;

public sealed record EmbeddedRawJpeg(byte[] Bytes, ushort Orientation);

/// <summary>Reads container information and camera-authored previews without unpacking the sensor raster.</summary>
public static class RawFileInspection
{
    internal const int MaximumEmbeddedJpegBytes = 32 * 1024 * 1024;

    public static bool SupportsExtension(string path)
    {
        var extension = Path.GetExtension(path);
        return RawToJpegDefaults.CandidateRawExtensions.Contains(extension) ||
            extension.ToUpperInvariant() is ".SR2" or ".SRF" or ".CRW" or ".RAW" or ".MEF" or ".MOS";
    }

    [DllImport("KitaoSonyYcc0222", EntryPoint = "x3f_visible_size", ExactSpelling = true,
        CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
    private static extern int ReadX3fVisibleSize(string path, out int width, out int height);

    /// <summary>Returns LibRaw's pre-rotation visible dimensions, excluding sensor borders.</summary>
    public static (int Width, int Height)? TryGetVisibleSize(string path)
    {
        try
        {
            if (OperatingSystem.IsWindows() && Environment.Is64BitProcess &&
                Path.GetExtension(path).Equals(".x3f", StringComparison.OrdinalIgnoreCase))
                return ReadX3fVisibleSize(path, out var width, out var height) == 0 ? (width, height) : null;
            using var context = RawContext.OpenFile(path);
            return context.Width > 0 && context.Height > 0 ? (context.Width, context.Height) : null;
        }
        catch (LibRawException ex) when (CanTrySonySidecar(path, ex))
        {
            try { return SonyYccRawDecoder.TryGetVisibleSize(path); }
            catch (Exception failure) when (IsUnavailable(failure)) { return null; }
        }
        catch (Exception ex) when (IsUnavailable(ex)) { return null; }
    }

    public static EmbeddedRawJpeg? TryReadCameraJpeg(string path, CancellationToken token = default)
    {
        if (!SupportsExtension(path)) return null;
        token.ThrowIfCancellationRequested();
        try
        {
            var jpeg = ReadCameraJpeg(path);
            if (jpeg is not { Length: > 3 } || jpeg[0] != 0xff || jpeg[1] != 0xd8) return null;
            token.ThrowIfCancellationRequested();
            return new(jpeg, LibRawDecoder.ReadViewingOrientation(path));
        }
        catch (Exception ex) when (IsUnavailable(ex)) { return null; }
    }

    private static byte[]? ReadCameraJpeg(string path)
    {
        try
        {
            using var context = RawContext.OpenFile(path);
            context.UnpackThumbnail(0);
            using var thumbnail = context.MakeDcrawMemoryThumbnail();
            if (thumbnail.ImageType != ProcessedImageType.Jpeg || thumbnail.DataSize is <= 0 or > MaximumEmbeddedJpegBytes)
                return null;
            // Sdcb.AsSpan<T>() accepts Bitmap only. The JPEG's byte count is already checked above.
            var jpeg = new byte[thumbnail.DataSize];
            Marshal.Copy(thumbnail.DataPointer, jpeg, 0, jpeg.Length);
            return jpeg;
        }
        catch (LibRawException ex) when (CanTrySonySidecar(path, ex)) { return SonyYccRawDecoder.TryGetCameraJpeg(path); }
    }

    private static bool CanTrySonySidecar(string path, LibRawException ex) => (int)ex.ErrorCode == -2 &&
        OperatingSystem.IsWindows() && Environment.Is64BitProcess &&
        Path.GetExtension(path).Equals(".arw", StringComparison.OrdinalIgnoreCase);

    private static bool IsUnavailable(Exception ex) => ex is LibRawException or IOException or UnauthorizedAccessException or
        DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or TypeInitializationException or NotSupportedException;
}
