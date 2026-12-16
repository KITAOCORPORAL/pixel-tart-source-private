namespace RAWSelectionAssistant.Core.Models;

/// <summary>Stable photographer markers shared by library, tethering and darkroom.
/// Stored strings from older projects remain unchanged; an empty marker clears the label.</summary>
public static class PhotoColorLabels
{
    public static IReadOnlyList<string> Colors { get; } = Array.AsReadOnly(new[] { "红", "橙", "黄", "绿", "青", "蓝", "紫" });
    public static IReadOnlyList<string> WithClear { get; } = Array.AsReadOnly(new[] { "", "红", "橙", "黄", "绿", "青", "蓝", "紫" });
}
