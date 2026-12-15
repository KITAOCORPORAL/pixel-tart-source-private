using System.Runtime.InteropServices;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.Core.Services.RawToJpeg;

/// <summary>Side-by-side LibRaw 0.22.2 for A7 IV Sony YCbCr Lossless Compressed RAW 2 only.
/// The 0.21 Bayer renderer and its professional linear ABI remain independent.</summary>
internal static class SonyYccRawDecoder
{
    private const string Library = "KitaoSonyYcc0222";
    private const int FileUnsupported = -2;

    [StructLayout(LayoutKind.Sequential)]
    private struct SourceInfo { public int RawWidth, RawHeight; public long UnixSeconds; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Bitmap { public IntPtr Owner, Pixels; public int Width, Height, Bits, Bytes; }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Progress(IntPtr data, int stage, int current, int total);

    [DllImport(Library, EntryPoint = "sony_ycc_open", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
    private static extern int Open(string path, out IntPtr decoder, out SourceInfo info);
    [DllImport(Library, EntryPoint = "sony_ycc_develop", CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
    private static extern int Develop(IntPtr decoder, int bits, int autoRotate, int cameraWb, Progress cancellation,
        out int stage, out Bitmap bitmap);
    [DllImport(Library, EntryPoint = "sony_ycc_close", CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
    private static extern void Close(IntPtr decoder);
    [DllImport(Library, EntryPoint = "sony_ycc_free_image", CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
    private static extern void Free(IntPtr image);

    [DllImport(Library, EntryPoint = "sony_ycc_visible_size", CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
    private static extern void ReadVisibleSize(IntPtr decoder, out int width, out int height);

    [DllImport(Library, EntryPoint = "sony_ycc_thumbnail", CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
    private static extern int ReadThumbnail(IntPtr decoder, out Bitmap image);

    internal static (int Width, int Height)? TryGetVisibleSize(string path)
    {
        if (Open(path, out var decoder, out _) != 0) return null;
        try
        {
            ReadVisibleSize(decoder, out var width, out var height);
            return width > 0 && height > 0 ? (width, height) : null;
        }
        finally { Close(decoder); }
    }

    internal static byte[]? TryGetCameraJpeg(string path)
    {
        if (Open(path, out var decoder, out _) != 0) return null;
        Bitmap image = default;
        try
        {
            if (ReadThumbnail(decoder, out image) != 0 || image.Pixels == IntPtr.Zero ||
                image.Bytes is <= 0 or > RawFileInspection.MaximumEmbeddedJpegBytes) return null;
            var jpeg = new byte[image.Bytes];
            Marshal.Copy(image.Pixels, jpeg, 0, jpeg.Length);
            return jpeg;
        }
        finally
        {
            if (image.Owner != IntPtr.Zero) Free(image.Owner);
            Close(decoder);
        }
    }

    internal static bool TryDecode<T>(string path, RawToJpegOptions options, int viewingEdge, CancellationToken token,
        Func<RawBitmap, RawImageMetadata, T> consume, out T result)
    {
        result = default!;
        token.ThrowIfCancellationRequested();
        var error = Open(path, out var decoder, out var info);
        if (error == FileUnsupported) return false;
        if (error != 0) throw Failure("OpenFile", error);
        Bitmap image = default;
        try
        {
            RawImageMetadata metadata;
            try
            {
                var orientation = options.AutoRotate ? (ushort)1 : LibRawDecoder.ReadViewingOrientation(path);
                DateTimeOffset? capturedAt = info.UnixSeconds > 0 ? DateTimeOffset.FromUnixTimeSeconds(info.UnixSeconds) : null;
                metadata = new("Sony", "ILCE-7M4", capturedAt, orientation, "sRGB");
                using var reservation = viewingEdge > 0
                    ? StudioGlobalResources.ReserveWork(checked((long)info.RawWidth * info.RawHeight * 28)) : null;
                error = Develop(decoder, options.DecodeMode == RawDecodeMode.ProfessionalDecode ? 16 : 8,
                    options.AutoRotate ? 1 : 0, options.UseCameraWhiteBalance ? 1 : 0,
                    (_, _, _, _) => token.IsCancellationRequested ? 1 : 0, out var stage, out image);
                token.ThrowIfCancellationRequested();
                if (error != 0) throw Failure(stage switch { 1 => "Unpack", 2 => "DcrawProcess", _ => "MakeMemoryImage" }, error);
            }
            finally { Close(decoder); }
            result = consume(new(image.Width, image.Height, image.Bits, 3, image.Bytes, image.Pixels), metadata);
            return true;
        }
        finally { if (image.Owner != IntPtr.Zero) Free(image.Owner); }
    }

    private static RawDecodeException Failure(string stage, int code) => new(ErrorCodeCatalog.DecodeFailed,
        $"Sony Lossless Compressed RAW 2 在 {stage} 阶段解码失败（LibRaw 0.22.2，{code}）。")
        { Stage = stage, NativeCode = code, NativeName = "LibRaw 0.22.2 Sony YCbCr" };
}
