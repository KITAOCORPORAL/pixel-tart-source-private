using System.Diagnostics;
using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.OnlineSelection;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class Rc8SelectionWorkspaceAtomicTests
{
    private static SelectionWorkspaceSnapshot Snapshot(string name)
    {
        var project = SelectionProjectFactory.CreateDraft(name, "isolated customer", 1);
        return new([project], [], [], []);
    }

    private static void RequireWindows()
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("Windows atomic replacement and file sharing regression.");
    }

    private static async Task WaitForStagingAsync(string file, Task saving)
    {
        var directory = Path.GetDirectoryName(file)!;
        var pattern = Path.GetFileName(file) + ".*.tmp";
        var timer = Stopwatch.StartNew();
        while (!Directory.EnumerateFiles(directory, pattern).Any() && timer.Elapsed < TimeSpan.FromSeconds(2))
        {
            if (saving.IsCompleted) await saving;
            await Task.Delay(5);
        }
        Assert.IsTrue(Directory.EnumerateFiles(directory, pattern).Any(), "Own staged snapshot must exist before testing publication contention.");
    }

    [TestMethod]
    public async Task PublicationRetriesAfterAReadHandleReleasesItsDeleteDenial()
    {
        RequireWindows(); using var root = new TempDirectory(); var file = root.Combine("selection.json");
        var first = new JsonSelectionWorkspaceStore(file); var second = new JsonSelectionWorkspaceStore(file);
        await first.SaveAsync(Snapshot("old"));
        using var blocking = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        var saving = second.SaveAsync(Snapshot("new"));
        try
        {
            await WaitForStagingAsync(file, saving);
            Assert.IsFalse(saving.IsCompleted, "Publication remains pending while the actual Windows reader denies deletion.");
        }
        finally { blocking.Dispose(); }
        await saving.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreEqual("new", (await first.LoadAsync()).Projects.Single().Name);
        Assert.HasCount(1, Directory.GetFiles(root.Path));
    }

    [TestMethod]
    public async Task ExhaustedPublicationRetriesPreserveTheOriginalBytesAndRemoveOnlyOwnStaging()
    {
        RequireWindows(); using var root = new TempDirectory(); var file = root.Combine("selection.json");
        var store = new JsonSelectionWorkspaceStore(file); await store.SaveAsync(Snapshot("old"));
        var before = await File.ReadAllBytesAsync(file);
        using (var blocking = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var saving = new JsonSelectionWorkspaceStore(file).SaveAsync(Snapshot("not committed"));
            Exception? failure = null;
            try { await saving.WaitAsync(TimeSpan.FromSeconds(5)); }
            catch (Exception error) { failure = error; }
            Assert.IsNotNull(failure, "A reader that never permits replacement must not be reported as saved.");
            Assert.IsTrue(failure is IOException or UnauthorizedAccessException);
            Assert.IsTrue((failure.HResult & 0xFFFF) is 5 or 32 or 33, "Only the actual Windows sharing/access failure is expected, not a timeout or data error.");
            CollectionAssert.AreEqual(before, await File.ReadAllBytesAsync(file));
            Assert.HasCount(1, Directory.GetFiles(root.Path));
        }
        Assert.AreEqual("old", (await store.LoadAsync()).Projects.Single().Name);
    }

    [TestMethod]
    public async Task CancellationInterruptsPublicationBackoffWithoutChangingTheOriginal()
    {
        RequireWindows(); using var root = new TempDirectory(); var file = root.Combine("selection.json");
        var store = new JsonSelectionWorkspaceStore(file); await store.SaveAsync(Snapshot("old"));
        var before = await File.ReadAllBytesAsync(file); using var cancellation = new CancellationTokenSource();
        using (var blocking = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var saving = new JsonSelectionWorkspaceStore(file).SaveAsync(Snapshot("cancelled"), cancellation.Token);
            await WaitForStagingAsync(file, saving);
            cancellation.Cancel();
            await Assert.ThrowsAsync<OperationCanceledException>(async () => await saving.WaitAsync(TimeSpan.FromSeconds(5)));
            CollectionAssert.AreEqual(before, await File.ReadAllBytesAsync(file));
            Assert.HasCount(1, Directory.GetFiles(root.Path));
        }
        Assert.AreEqual("old", (await store.LoadAsync()).Projects.Single().Name);
    }

    [TestMethod]
    public async Task ExternalDeleteSharingReaderMayBlockButCannotCauseAnUnsafeReplacementFallback()
    {
        RequireWindows(); using var root = new TempDirectory(); var file = root.Combine("selection.json");
        var first = new JsonSelectionWorkspaceStore(file); var second = new JsonSelectionWorkspaceStore(file);
        await first.SaveAsync(Snapshot("old")); var original = await File.ReadAllBytesAsync(file);
        await using (var oldReader = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
            32768, FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            Exception? blocked = null;
            try { await second.SaveAsync(Snapshot("new")).WaitAsync(TimeSpan.FromSeconds(5)); }
            catch (Exception error) { blocked = error; }
            // FileShare.Delete is permission, not a guarantee that Windows MoveFileEx
            // can replace a live image. Never delete or use ReplaceFile to force it.
            if (blocked is not null)
            {
                Assert.IsTrue(blocked is IOException or UnauthorizedAccessException);
                Assert.IsTrue((blocked.HResult & 0xFFFF) is 5 or 32 or 33);
                CollectionAssert.AreEqual(original, await File.ReadAllBytesAsync(file));
            }
            var old = await JsonSerializer.DeserializeAsync<SelectionWorkspaceSnapshot>(oldReader);
            Assert.AreEqual("old", old!.Projects.Single().Name);
            Assert.HasCount(1, Directory.GetFiles(root.Path));
        }
        await second.SaveAsync(Snapshot("new"));
        Assert.AreEqual("new", (await first.LoadAsync()).Projects.Single().Name);
    }

    [TestMethod]
    public async Task TwoStoreInstancesConcurrentReadsAndAtomicWritesNeverObservePartialJson()
    {
        RequireWindows(); using var root = new TempDirectory(); var file = root.Combine("selection.json");
        var reader = new JsonSelectionWorkspaceStore(file); var writer = new JsonSelectionWorkspaceStore(file);
        var suffix = new string('x', 64 * 1024); await writer.SaveAsync(Snapshot("0/" + suffix));
        async Task ReadAll()
        {
            for (var i = 0; i < 40; i++)
            {
                var value = await reader.LoadAsync(); Assert.HasCount(1, value.Projects);
                var name = value.Projects.Single().Name; var separator = name.IndexOf('/');
                Assert.IsTrue(separator > 0 && int.TryParse(name.AsSpan(0, separator), out var version) && version is >= 0 and <= 40);
                Assert.AreEqual(suffix, name[(separator + 1)..]);
                await Task.Yield();
            }
        }
        async Task WriteAll()
        {
            for (var i = 1; i <= 40; i++) { await writer.SaveAsync(Snapshot(i + "/" + suffix)); await Task.Yield(); }
        }
        await Task.WhenAll(ReadAll(), WriteAll()).WaitAsync(TimeSpan.FromSeconds(15));
        Assert.AreEqual("40/" + suffix, (await reader.LoadAsync()).Projects.Single().Name);
        Assert.HasCount(1, Directory.GetFiles(root.Path));
    }
}
