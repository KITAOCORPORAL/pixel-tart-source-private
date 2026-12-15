using System.Text.Json;
using System.Text.RegularExpressions;
using RAWSelectionAssistant.Core.Utilities;

namespace RAWSelectionAssistant.Core.Services.Projects;

// Machine-specific paths belong to this isolated workspace, never to a portable recipe or a client DTO.
public static class PhotographyFolders
{
    private static readonly object Gate = new();
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private static string FileName => Path.Combine(AppDataPaths.DataDirectory, "photography-folders.v1.json");
    public static string[] DefaultTemplate => ["01 原始拍摄", "02 客户送选", "03 客户已选", "04 后期成片", "05 最终交付"];
    public sealed record Preferences
    {
        public int Version { get; init; } = 1;
        public Dictionary<Guid,string> Roots { get; init; } = [];
        public string[] Recent { get; init; } = [];
        public string[] Favorites { get; init; } = [];
        public string[] Template { get; init; } = DefaultTemplate;
    }

    public static Preferences Load()
    {
        lock (Gate)
        {
            if (!File.Exists(FileName)) return new();
            var state = JsonSerializer.Deserialize<Preferences>(File.ReadAllBytes(FileName));
            if (state is not { Version: 1, Roots: not null, Recent: not null, Favorites: not null, Template: not null })
                throw new InvalidDataException("目录偏好无法读取，已保留原文件。");
            return state;
        }
    }

    public static string? ProjectRoot(Guid? projectId)
    {
        if (projectId is not Guid id || id == Guid.Empty) return null;
        try { return Load().Roots.TryGetValue(id, out var value) && !string.IsNullOrEmpty(value) && Path.IsPathFullyQualified(value) ? value : null; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException)
        { return null; } // A stale preference must not prevent opening an existing project.
    }

    private static void Update(Func<Preferences,Preferences> change)
    {
        lock (Gate)
        {
            Directory.CreateDirectory(AppDataPaths.DataDirectory);
            using var guard = new FileStream(FileName + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var data = change(Load());
            string pending = FileName + "." + Guid.NewGuid().ToString("N");
            using (var file = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { JsonSerializer.Serialize(file, data); file.Flush(true); }
            if (File.Exists(FileName)) File.Replace(pending, FileName, FileName + ".bak");
            else File.Move(pending, FileName, false);
        }
    }

    public static string Existing(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder)) throw new ArgumentException("请输入完整磁盘路径。");
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException("位置离线、不可访问或已移动。");
        return path;
    }
    public static void SetProjectRoot(Guid projectId, string folder)
    {
        if (projectId == Guid.Empty) throw new ArgumentException("请先保存摄影项目。");
        var path = Existing(folder);
        Update(p => { p.Roots[projectId] = path; return p; });
    }
    public static void Remember(string folder)
    {
        var path = Existing(folder);
        Update(p => p with { Recent = p.Recent.Prepend(path).Distinct(Paths).Take(12).ToArray() });
    }
    public static void ToggleFavorite(string folder)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        Update(p => p with { Favorites = p.Favorites.Contains(path,Paths)
            ? p.Favorites.Where(f => !Paths.Equals(f,path)).ToArray() : p.Favorites.Append(Existing(path)).ToArray() });
    }
    public static void SaveTemplate(IEnumerable<string> lines) => Update(p => p with { Template = ValidateTemplate(lines) });
    public static string[] ValidateTemplate(IEnumerable<string> lines)
    {
        var paths = lines.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Replace('/', '\\')).ToArray();
        if (paths.Length > 64 || paths.Distinct(Paths).Count() != paths.Length) throw new ArgumentException("目录模板不能重复，最多 64 行。");
        foreach (var path in paths)
        {
            var parts = path.Split('\\');
            if (parts.Length > 12 || parts.Any(part => string.IsNullOrWhiteSpace(part) || part != part.Trim() || part.EndsWith('.') ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || part.IndexOfAny("<>:\"|?*".ToCharArray()) >= 0 ||
                Regex.IsMatch(part, @"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])\s*(\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
                throw new ArgumentException("请输入相对目录名，可用 / 分层，不允许空段、上级目录、盘符或设备名。");
        }
        return paths;
    }
    public static void CreateChildren(string parent, IEnumerable<string> lines)
    {
        var root = Existing(parent);
        var paths = ValidateTemplate(lines);
        foreach (var path in paths)
        {
            var child = root;
            foreach (var part in path.Split('\\'))
            {
                child = Path.Combine(child, part);
                PlanningImageStorage.RejectLinks(root, child);
                if (File.Exists(child)) throw new IOException("同名文件已存在，未覆盖。");
            }
        }
        foreach (var path in paths)
        {
            var child = root;
            foreach (var part in path.Split('\\'))
            {
                child = Path.Combine(child, part);
                PlanningImageStorage.RejectLinks(root, child);
                Directory.CreateDirectory(child);
                PlanningImageStorage.RejectLinks(root, child);
            }
        }
    }
}
