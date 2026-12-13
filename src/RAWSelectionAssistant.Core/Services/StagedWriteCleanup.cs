namespace RAWSelectionAssistant.Core.Services;

/// <summary>Finish a write using its per-attempt temporary path, never the committed file.</summary>
internal static class StagedWriteCleanup
{
    public static void ReleaseWriter(string? temporary, SemaphoreSlim gate)
    {
        try
        {
            // A successful replace consumes the staging file. An interrupted write may leave it locked.
            if (temporary is not null && File.Exists(temporary)) File.Delete(temporary);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Report the original write failure or cancellation. Do not retry deletion by wildcard.
            System.Diagnostics.Trace.TraceWarning("Staging file cleanup deferred ({0}).", error.GetType().Name);
        }
        finally { gate.Release(); }
    }
}
