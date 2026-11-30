using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Tasks;

namespace RAWSelectionAssistant.Core.Services.RawToJpeg;

public interface IRawDecoder
{
    RawDecoderCapability GetCapability();
    Task<RawDecodedImage> DecodeAsync(string sourcePath, RawToJpegOptions options, CancellationToken cancellationToken = default);
}

/// <summary>Transfers a fresh, tightly packed RGB48 array. The producer must not reuse or retain it.</summary>
public interface IOwnedRgb48Decoder : IRawDecoder
{
    Task<OwnedRgb48Decode> DecodeOwnedRgb48Async(string sourcePath, RawToJpegOptions options, CancellationToken cancellationToken = default);
}

public sealed class OwnedRgb48Decode
{
    private RawDecodedImage? image;

    private OwnedRgb48Decode(RawDecodedImage image) => this.image = image;

    /// <summary>Transfers exclusive ownership; the caller must no longer read or write values.</summary>
    public static OwnedRgb48Decode FromOwnedArray(int width, int height, ushort[] values, RawImageMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(metadata);
        if (width <= 0 || height <= 0 || values.Length != checked(width * height * 3)) throw InvalidPrecision();
        return new(RawDecodedImage.FromRgb48(width, height, checked(width * 6), values, metadata));
    }

    internal RawDecodedImage Take() => Interlocked.Exchange(ref image, null)
        ?? throw new InvalidOperationException("RGB48 ownership has already been transferred.");

    internal static RawDecodeException InvalidPrecision() => new(ErrorCodeCatalog.DecodeFailed, "The camera RAW did not provide genuine 16-bit RGB output.");
}

public interface IRawJpegEncoder
{
    Task EncodeAsync(RawDecodedImage image, Stream destination, RawToJpegOptions options, CancellationToken cancellationToken = default);
}

public interface IRawToJpegSafeConversionService
{
    Task<RawToJpegBatchResult> ConvertAsync(Guid taskId, RawToJpegBatchRequest request,
        IProgress<(double Progress, string CurrentFile, TaskResultSummary Summary)>? progress = null,
        Func<RawToJpegItemResult, Task>? itemCompleted = null,
        CancellationToken cancellationToken = default);
}

public interface IRawToJpegRequestStore
{
    void Register(Guid taskId, RawToJpegBatchRequest request);
    bool TryGet(Guid taskId, out RawToJpegRecoveryCheckpoint checkpoint);
    void Update(Guid taskId, RawToJpegRecoveryCheckpoint checkpoint);
    void Remove(Guid taskId);
}

public interface IRawToJpegTaskCoordinator : ITaskCompletionStateProvider
{
    RawDecoderCapability GetCapability();
    Task<Guid> StartAsync(RawToJpegBatchRequest request, CancellationToken cancellationToken = default);
    Task CancelAsync(Guid taskId, CancellationToken cancellationToken = default);
    Task WaitForCompletionAsync(Guid taskId, CancellationToken cancellationToken = default);
}
