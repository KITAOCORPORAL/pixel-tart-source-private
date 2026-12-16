using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
namespace RAWSelectionAssistant.ViewModels;

public sealed partial class TetherReferenceModeViewModel
{
    // Opt-in evidence attaches immutable recipe identity to the actual published object.
    // Weak keys do not retain retired frames and normal editing never hashes a recipe.
    public sealed record PreviewFrameEvidence(long Publication, long RenderRevision, long InputRevision,
        long LatestInputAtPublication, Guid? AssetId, string RecipeSha256, bool Interactive,
        long RenderStartedTicks, long PublishedTicks, long Frequency, bool CacheHit, string Pipeline);
    private readonly ConditionalWeakTable<BitmapSource, PreviewFrameEvidence> _previewFrameEvidence = new();
    private long _previewPublication;
    private static bool PreviewEvidenceEnabled =>
        Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME") == "1" &&
        Environment.GetEnvironmentVariable("GUANGJING_PREVIEW_TRACE") is { Length: > 0 };
    public PreviewFrameEvidence? FrameEvidenceFor(BitmapSource image) =>
        _previewFrameEvidence.TryGetValue(image, out var evidence) ? evidence : null;
    internal void RecordIndependentPreviewPublication(BitmapSource image, object definition, long revision, long latestRevision, Guid? target, bool interactive, long started)
        => RecordPreviewPublication(image, definition, revision, revision, target, interactive, started, false, latestRevision, "IndependentRaw");
    private void RecordPreviewPublication(BitmapSource image, object stack,
        long renderRevision, long inputRevision, Guid? asset, bool interactive, long started, bool cacheHit, long? latestInput = null, string pipeline = "Editor", string? serializedRecipe = null)
    {
        if (!PreviewEvidenceEnabled) return;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(serializedRecipe ?? JsonSerializer.Serialize(stack))));
        var evidence = new PreviewFrameEvidence(++_previewPublication, renderRevision, inputRevision,
            latestInput ?? Volatile.Read(ref _scheduledEditRevision), asset, hash, interactive, started,
            Stopwatch.GetTimestamp(), Stopwatch.Frequency, cacheHit, pipeline);
        _previewFrameEvidence.Remove(image);
        _previewFrameEvidence.Add(image, evidence);
        StudioPreviewDiagnostics.Mark($"FramePublished:{evidence.Publication}:{renderRevision}:{inputRevision}:{evidence.LatestInputAtPublication}:{hash}:{(interactive ? "proxy" : "fine")}");
    }
}
