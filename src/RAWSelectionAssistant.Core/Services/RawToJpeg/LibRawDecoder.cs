using System.Collections.Concurrent;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using Sdcb.LibRaw;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.Core.Services.RawToJpeg;

public sealed class RawDecodeException(string errorCode, string message, Exception? innerException = null)
    : IOException(message, innerException)
{
    public string ErrorCode { get; } = errorCode;
    public string Stage {get;init;}="Unknown";
    public int? NativeCode {get;init;}
    public string? NativeName {get;init;}
}

// Only valid while the decoder-owned ProcessedImage (or Sony YCC bitmap) is alive.
internal readonly record struct RawBitmap(int Width, int Height, int Bits, int Channels, int DataSize, IntPtr Data)
{
    internal unsafe ReadOnlySpan<T> Samples<T>(int count) where T : unmanaged => new((void*)Data, count);
}

public sealed class LibRawDecoder : IRawDecoder
{
    private readonly ConcurrentDictionary<string, byte> _verifiedExtensions = new(StringComparer.OrdinalIgnoreCase);

    public RawDecoderCapability GetCapability()
    {
        try
        {
            return new(true, "LibRaw", RawContext.Version,
                RawToJpegDefaults.CandidateRawExtensions.OrderBy(x => x).ToArray(),
                _verifiedExtensions.Keys.OrderBy(x => x).ToArray());
        }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or TypeInitializationException)
        {
            return new(false, "LibRaw", null,
                RawToJpegDefaults.CandidateRawExtensions.OrderBy(x => x).ToArray(), [], "Native decoder unavailable.");
        }
    }

    /// <summary>Best-effort embedded preview. Failure returns null so professional decode can continue.</summary>
    public Task<RawDecodedImage?> TryDecodeEmbeddedPreviewAsync(string sourcePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        return Task.Run(() => TryDecodeEmbeddedPreviewCore(Path.GetFullPath(sourcePath), cancellationToken), cancellationToken);
    }

    private static RawDecodedImage? TryDecodeEmbeddedPreviewCore(string sourcePath, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            using var context = RawContext.OpenFile(sourcePath);
            context.UnpackThumbnail(0);
            token.ThrowIfCancellationRequested();
            using var preview = context.MakeDcrawMemoryThumbnail();
            if (preview.ImageType != ProcessedImageType.Bitmap || preview.Bits != 8 || preview.Channels != 3 || preview.Width <= 0 || preview.Height <= 0)
                return null;
            var stride = checked(preview.Width * 3);
            var count = checked(stride * preview.Height);
            if (preview.DataSize < count) return null;
            var pixels = preview.AsSpan<byte>()[..count].ToArray();
            var parameters = context.ImageParams;
            return new RawDecodedImage(preview.Width, preview.Height, stride, pixels,
                new RawImageMetadata(string.IsNullOrWhiteSpace(parameters.Make) ? null : parameters.Make.Trim(),
                    string.IsNullOrWhiteSpace(parameters.Model) ? null : parameters.Model.Trim(), null, 1, "sRGB"));
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is LibRawException or IOException or InvalidDataException or DllNotFoundException or BadImageFormatException)
        { return null; }
    }

    public Task<RawDecodedImage> DecodeAsync(string sourcePath, RawToJpegOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        options.Validate();
        var fullPath = Path.GetFullPath(sourcePath);
        var extension = Path.GetExtension(fullPath);
        if (!RawToJpegDefaults.CandidateRawExtensions.Contains(extension))
            throw new RawDecodeException(ErrorCodeCatalog.UnsupportedFormat, "The selected file is not a candidate RAW format.");

        return Task.Run(() => DecodeCore(fullPath, extension, options, cancellationToken, viewingEdge: 0, CopyDecodedImage), cancellationToken);
    }

    /// <summary>Viewing-only exact sample extraction after unchanged full native development.
    /// Does not use embedded JPEG, half-size, alternate color math, or mutate normal export decode.</summary>
    public Task<RawDecodedImage> DecodeViewingProxyAsync(string path,int edge,CancellationToken token=default)
    {
        if(edge is <1 or >1600)throw new ArgumentOutOfRangeException(nameof(edge));
        return Task.Run(()=>DecodeCore(Path.GetFullPath(path),Path.GetExtension(path),new RawToJpegOptions(AutoRotate:false,DecodeMode:RawDecodeMode.ProfessionalDecode),token,edge,CopyDecodedImage),token);
    }

    internal Task<HighBitDepthImageBuffer> DecodeUprightMasterAsync(string path, CancellationToken token)
    {
        var fullPath = Path.GetFullPath(path);
        var options = new RawToJpegOptions(AutoRotate: false, DecodeMode: RawDecodeMode.ProfessionalDecode);
        return Task.Run(() => DecodeCore(fullPath, Path.GetExtension(fullPath), options, token, viewingEdge: 0, CopyUprightMaster), token);
    }

    private T DecodeCore<T>(string sourcePath, string extension, RawToJpegOptions options, CancellationToken cancellationToken,
        int viewingEdge, Func<RawBitmap, RawImageMetadata, int, CancellationToken, T> copyPixels)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var before = new FileInfo(sourcePath);
        if (!before.Exists)
            throw new RawDecodeException(ErrorCodeCatalog.SourceNotFound, "The RAW source is unavailable.");

        var expectedLength = before.Length;
        var expectedModified = before.LastWriteTimeUtc;
        var stage="OpenFile";
        try
        {
            // MakeDcrawMemoryImage owns an independent allocation. Only the processed
            // image survives Develop; the unpacked sensor and decoder buffers can go.
            ProcessedImage developed;
            RawImageMetadata metadata;
            try
            {
                developed = Develop(out metadata);
            }
            catch (LibRawException ex) when (stage == "OpenFile" && (int)ex.ErrorCode == -2 &&
                OperatingSystem.IsWindows() && Environment.Is64BitProcess && extension.Equals(".arw", StringComparison.OrdinalIgnoreCase))
            {
                if (SonyYccRawDecoder.TryDecode(sourcePath, options, viewingEdge, cancellationToken, Finish, out var sonyResult))
                    return sonyResult;
                throw;
            }
            using (developed)
            {
                if (developed.ImageType != ProcessedImageType.Bitmap)
                    throw new RawDecodeException(ErrorCodeCatalog.DecodeFailed, "The decoder did not return an RGB bitmap.");
                return Finish(new(developed.Width, developed.Height, developed.Bits, developed.Channels,
                    checked((int)developed.DataSize), developed.DataPointer), metadata);
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (RawDecodeException) { throw; }
        catch (FileNotFoundException ex)
        {
            throw new RawDecodeException(ErrorCodeCatalog.SourceNotFound, "The RAW source is unavailable.", ex);
        }
        catch (Exception ex) when (ex is LibRawException or DllNotFoundException or BadImageFormatException or InvalidDataException)
        {
            var code = ex is DllNotFoundException or BadImageFormatException
                ? ErrorCodeCatalog.UnsupportedFormat
                : ErrorCodeCatalog.DecodeFailed;
            if(stage=="OpenFile"&&ex is LibRawException unsupported&&unsupported.ErrorCode.ToString()=="FileUnsupported")code="RAW_NATIVE_FILE_UNSUPPORTED";
            throw new RawDecodeException(code, "The RAW file could not be decoded safely.", ex){Stage=stage,NativeCode=ex is LibRawException native?(int)native.ErrorCode:null,NativeName=ex is LibRawException named?named.ErrorCode.ToString():null};
        }

        T Finish(RawBitmap bitmap, RawImageMetadata metadata)
        {
            if (bitmap.Channels != 3 || bitmap.Bits is not (8 or 16) || bitmap.Data == IntPtr.Zero ||
                bitmap.Width <= 0 || bitmap.Height <= 0 ||
                bitmap.DataSize < checked(bitmap.Width * bitmap.Height * 3 * (bitmap.Bits / 8)))
                throw new RawDecodeException(ErrorCodeCatalog.CorruptedImage, "The decoder returned an incomplete RGB bitmap.");
            cancellationToken.ThrowIfCancellationRequested();
            var result = copyPixels(bitmap, metadata, viewingEdge, cancellationToken);
            try
            {
                before.Refresh();
                if (!before.Exists || before.Length != expectedLength || before.LastWriteTimeUtc != expectedModified)
                    throw new RawDecodeException(ErrorCodeCatalog.SourceChanged, "The RAW source changed during decoding.");
                _verifiedExtensions.TryAdd(extension.ToUpperInvariant(), 0);
                return result;
            }
            catch
            {
                if (result is IDisposable owned) owned.Dispose();
                throw;
            }
        }

        ProcessedImage Develop(out RawImageMetadata metadata)
        {
            using var context = RawContext.OpenFile(sourcePath);
            using var viewingWork = viewingEdge > 0
                ? StudioGlobalResources.ReserveWork(checked((long)context.RawWidth * context.RawHeight * 28)) : null;
            var imageParams = context.ImageParams;
            var otherParams = context.ImageOtherParams;
            stage = "Metadata";
            var sourceOrientation = viewingEdge > 0 ? ReadViewingOrientation(sourcePath) : ReadOrientation(sourcePath);
            DateTimeOffset? capturedAt = otherParams.Timestamp > 0
                ? DateTimeOffset.FromUnixTimeSeconds(otherParams.Timestamp) : null;
            metadata = new(NullIfBlank(imageParams.Make), NullIfBlank(imageParams.Model), capturedAt,
                options.AutoRotate ? (ushort)1 : sourceOrientation, "sRGB");

            stage = "Unpack";
            context.Unpack();
            cancellationToken.ThrowIfCancellationRequested();
            stage = "DcrawProcess";
            context.DcrawProcess(output =>
            {
                output.HalfSize = false;
                output.UseCameraWb = options.UseCameraWhiteBalance;
                output.UseAutoWb = !options.UseCameraWhiteBalance;
                output.UseCameraMatrix = true;
                output.OutputColor = LibRawColorSpace.SRGB;
                output.OutputBps = options.DecodeMode == RawDecodeMode.ProfessionalDecode ? 16 : 8;
                output.OutputTiff = false;
                output.Interpolation = true;
                if (!options.AutoRotate) output.UserFlip = 0;
            });
            cancellationToken.ThrowIfCancellationRequested();
            return context.MakeDcrawMemoryImage();
        }
    }

    private static HighBitDepthImageBuffer CopyUprightMaster(RawBitmap processed, RawImageMetadata metadata, int _, CancellationToken token)
    {
        if (processed.Bits != 16)
            throw new RawDecodeException(ErrorCodeCatalog.DecodeFailed, "The camera RAW did not provide genuine 16-bit RGB output.");
        if (!string.Equals(metadata.ColorSpace, "sRGB", StringComparison.OrdinalIgnoreCase))
            throw new RawDecodeException(ErrorCodeCatalog.DecodeFailed, "The RAW output color space is not supported by Color Studio.");
        var count = checked(processed.Width * processed.Height * 3);
        return RawImageOrientation.ConvertRgb48Upright(processed.Width, processed.Height, processed.Samples<ushort>(count), metadata, 16, token);
    }

    private static RawDecodedImage CopyDecodedImage(RawBitmap processed, RawImageMetadata metadata, int viewingEdge, CancellationToken token)
    {
        int width = processed.Width, height = processed.Height;
        int samples = checked(width * height * 3);
        if (processed.Bits == 8)
            return new(width, height, checked(width * 3), processed.Samples<byte>(samples).ToArray(), metadata);

        var original = processed.Samples<ushort>(samples);
        if (viewingEdge == 0)
            return RawDecodedImage.FromRgb48(width, height, checked(width * 6), original.ToArray(), metadata);

        var scale = Math.Min(1, viewingEdge / (double)Math.Max(width, height));
        var resultWidth = Math.Max(1, (int)Math.Round(width * scale));
        var resultHeight = Math.Max(1, (int)Math.Round(height * scale));
        var pixels = new ushort[checked(resultWidth * resultHeight * 3)];
        for (var y = 0; y < resultHeight; y++)
        {
            token.ThrowIfCancellationRequested();
            var sy = Math.Min(height - 1, (int)((y + .5) * height / resultHeight));
            for (var x = 0; x < resultWidth; x++)
            {
                var sx = Math.Min(width - 1, (int)((x + .5) * width / resultWidth));
                original.Slice((sy * width + sx) * 3, 3).CopyTo(pixels.AsSpan((y * resultWidth + x) * 3));
            }
        }
        return RawDecodedImage.FromRgb48(resultWidth, resultHeight, checked(resultWidth * 6), pixels, metadata);
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    internal static ushort ReadViewingOrientation(string sourcePath)
    {
        try
        {
            var directories=ImageMetadataReader.ReadMetadata(sourcePath).OfType<ExifIfd0Directory>().ToArray();
            var orientations=directories.Where(d=>d.ContainsTag(ExifDirectoryBase.TagOrientation)).Select(d=>d.GetInt32(ExifDirectoryBase.TagOrientation)).Distinct().ToArray();
            if(orientations.Length==0)return 1; // existing documented absent-tag rule
            if(orientations.Length!=1||orientations[0] is <1 or >8)throw new InvalidDataException("RAW orientation invalid/ambiguous");
            return (ushort)orientations[0];
        }
        catch(Exception e)when(e is IndexOutOfRangeException or ImageProcessingException or ArgumentException or NotSupportedException)
        {
            if(TryReadTiffIfd0Orientation(sourcePath,out var orientation))return orientation;
            throw new RawDecodeException("RAW_VIEWING_METADATA","RAW metadata orientation could not be independently established; no guessed orientation or embedded preview.",e){Stage="Metadata"};
        }
    }
    // Bounded standard TIFF IFD0 only. MakerNotes and image/color data are not interpreted.
    internal static bool TryReadTiffIfd0Orientation(string path,out ushort orientation)
    {
        orientation=0;using var stream=File.OpenRead(path);using var reader=new BinaryReader(stream);if(stream.Length<8)return false;
        var order=reader.ReadBytes(2);bool little=order.SequenceEqual(new byte[]{73,73});if(!little&&!order.SequenceEqual(new byte[]{77,77}))return false;
        ushort U16(){var b=reader.ReadBytes(2);if(b.Length!=2)throw new EndOfStreamException();return little?System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(b):System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(b);}
        uint U32(){var b=reader.ReadBytes(4);if(b.Length!=4)throw new EndOfStreamException();return little?System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(b):System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(b);}
        try{if(U16()!=42)return false;uint offset=U32();if(offset<8||offset>stream.Length-2)return false;stream.Position=offset;int count=U16();if(count>4096||stream.Position+(long)count*12+4>stream.Length)return false;ushort? found=null;for(int i=0;i<count;i++){var tag=U16();var type=U16();var n=U32();var value=reader.ReadBytes(4);if(tag!=274)continue;if(found is not null||type!=3||n!=1)return false;var v=little?System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(value):System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(value);if(v is <1 or >8)return false;found=v;}if(found is null)return false;orientation=found.Value;return true;}catch(EndOfStreamException){return false;}
    }

    private static ushort ReadOrientation(string sourcePath)
    {
        try
        {
            var directory = ImageMetadataReader.ReadMetadata(sourcePath).OfType<ExifIfd0Directory>().FirstOrDefault();
            return directory?.TryGetInt32(ExifDirectoryBase.TagOrientation, out var orientation) == true && orientation is >= 1 and <= 8
                ? (ushort)orientation
                : (ushort)1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ImageProcessingException or ArgumentException or NotSupportedException)
        {
            return 1;
        }
    }
}
