using System.IO;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Services.Projects;

internal static partial class Driver
{
    const string Approved = "客户送选亮版";
    const string Alternate = "摄影师暗版";

    // Product stores prepare just the two originals and the initial edits. All selection,
    // publishing, changes to the main variant and exports take place in the running app.
    static Guid Seed()
    {
        SQLitePCL.Batteries_V2.Init();
        var library = new AssetLibraryContainerService().CreateAsync(P("QA.ptlibrary"), "同名交付验证").GetAwaiter().GetResult();
        var assets = new SqliteAssetLibraryRepository(library.DatabasePath);
        var versions = new StudioVersionRepository(P("runtime/Data/StudioVersions"));
        var targets = new List<ColorStudioSessionTarget>();
        var dirs = new List<string>();
        try
        {
            foreach (var label in new[] { "A", "B" })
            {
                var path = P(label + "/FRAME.jpg");
                dirs.Add(Path.GetDirectoryName(path)!);
                var asset = assets.ImportWithIdentitiesAsync([new(path, ComputeContentHash: true)]).GetAwaiter().GetResult().Items.Single();
                assets.UpdateAssetsMetadataAsync([asset.AssetId], label == "A" ? 4 : 2).GetAwaiter().GetResult();
                var hash = Hash(path);
                var key = StudioVersionRepository.Identity(library.LibraryId, asset.AssetId, hash);
                var film = new PixelTartFilmSettings();
                var original = new StudioEditVersion(Guid.NewGuid(), "原片 " + label, DateTimeOffset.UtcNow,
                    library.LibraryId, asset.AssetId, hash, null, null, film, ColorStudioMatchEngine.Stable, MatchV4ExecutionMode.Auto) { IsOriginal = true };
                var layerId = Guid.NewGuid();
                ColorAdjustmentStack Tone(double ev) => new([new(layerId, ColorStudioNodeType.BasicTone, "基础曝光",
                    NumericParameters: new Dictionary<string, double> { ["exposure"] = ev })]);
                var sent = original with { Id = Guid.NewGuid(), Name = label == "B" ? Approved : "红色方形", IsOriginal = false,
                    IsMain = true, MainExplicit = true, Stack = label == "B" ? Tone(1.25) : null };
                var edits = new List<StudioEditVersion> { original, sent };
                if (label == "B") edits.Add(sent with { Id = Guid.NewGuid(), Name = Alternate, Stack = Tone(-1.5), IsMain = false, MainExplicit = false });
                var catalog = versions.SaveAsync(versions.LoadAsync(key).GetAwaiter().GetResult(), edits, sent.Id).GetAwaiter().GetResult();
                targets.Add(new(Guid.NewGuid(), path, asset.AssetId, true, null, sent.Stack, film,
                    LibraryId: library.LibraryId, SourceHash: hash, EditVersions: catalog.Versions, ActiveEditVersionId: sent.Id, CatalogRevision: catalog.Revision));
            }
        }
        finally { assets.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
        var project = new PhotoProjectRecord { Name = "客户确认后改主变体", SourceDirectories = dirs };
        Directory.CreateDirectory(P("runtime/Projects"));
        Write("runtime/Projects/projects.json", new[] { project });
        Write("runtime/settings.json", new { AssetLibraryPortable = new { Version = 1, CurrentContainerPath = library.ContainerPath,
            RecentLibraries = new[] { new { library.LibraryId, library.DisplayName, library.ContainerPath, LastOpenedAt = DateTimeOffset.UtcNow } } } });
        ColorStudioSessionStore.SaveCheckedAsync(work, new(targets, targets[1].Id) { EmbeddedVersionsAuthoritative = true,
            WorkflowProjectId = project.Id }, null).GetAwaiter().GetResult();
        File.Copy(work, P("before-publication.json"));
        return project.Id;
    }
}
