using System.IO;

namespace RAWSelectionAssistant.WpfTests;

internal static class IsolatedFixtureOutput
{
    // The test runner supplies a fresh, explicit runtime for each full suite.
    // No implicit current-directory or user-profile fallback for fixture writes.
    public static string Resolve(string variable, string name)
    {
        var configured = Environment.GetEnvironmentVariable(variable);
        if (!string.IsNullOrWhiteSpace(configured) && Path.IsPathFullyQualified(configured)) return configured;
        var runtime = Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT");
        if (Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME") != "1" ||
            string.IsNullOrWhiteSpace(runtime) || !Path.IsPathFullyQualified(runtime) || !Directory.Exists(runtime))
            throw new InvalidOperationException("Explicit isolated output required");
        return Directory.CreateDirectory(Path.Combine(runtime, "fixture-outputs", name)).FullName;
    }
}
