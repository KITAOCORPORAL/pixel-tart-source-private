using System.Collections;
using Microsoft.Data.Sqlite;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Database;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class MediaIndexWriteTests
{
    [TestMethod]
    public async Task PreparedInsertPreservesPerFileFieldsAndReplacesOnlyGlobalIndex()
    {
        using var temp = new TempDirectory(); var db = new PixelTartDatabase(temp.Combine("index.db"));
        Assert.IsTrue((await new DatabaseMigrator(db, new DatabaseBackupService(db, temp.Combine("backups"))).MigrateAsync()).Success);
        var repository = new SqliteMediaIndexRepository(db);
        var when = new DateTime(2026, 12, 13, 9, 0, 0, DateTimeKind.Utc);
        var rows = new[] {
            new MediaFileRecord { FullPath = temp.Combine("A.JPG"), FileName = "A.JPG", Extension = ".JPG", Size = 9, LastWriteTimeUtc = when, Category = FileCategory.Jpeg },
            new MediaFileRecord { FullPath = temp.Combine("B.ARW"), FileName = "B.ARW", Extension = ".ARW", Size = 999999, LastWriteTimeUtc = when.AddSeconds(1), Category = FileCategory.Raw } };
        await repository.ReplaceAsync(rows);
        var loaded = await repository.LoadAsync();
        Assert.HasCount(2, loaded);
        foreach (var expected in rows)
        {
            var actual = loaded.Single(x => x.FullPath == expected.FullPath);
            Assert.AreEqual(expected.FileName, actual.FileName); Assert.AreEqual(expected.Size, actual.Size);
            Assert.AreEqual(expected.Extension, actual.Extension); Assert.AreEqual(expected.Category, actual.Category);
            Assert.AreEqual(expected.LastWriteTimeUtc, actual.LastWriteTimeUtc);
        }
        await repository.ReplaceAsync([rows[1], rows[1]]);
        Assert.HasCount(2, await repository.LoadAsync(), "Do not silently deduplicate caller records.");
        await repository.ReplaceAsync([]); Assert.IsEmpty(await repository.LoadAsync());
    }

    [TestMethod]
    public async Task CancellationAfterDeleteAndFirstInsertRollsBackOriginalIndex()
    {
        using var temp = new TempDirectory(); var db = new PixelTartDatabase(temp.Combine("cancel.db"));
        Assert.IsTrue((await new DatabaseMigrator(db, new DatabaseBackupService(db, temp.Combine("backups"))).MigrateAsync()).Success);
        var repository = new SqliteMediaIndexRepository(db);
        var old = new MediaFileRecord { FullPath = temp.Combine("old.JPG"), FileName = "old.JPG", Extension = ".JPG", LastWriteTimeUtc = DateTime.UtcNow, Category = FileCategory.Jpeg };
        await repository.ReplaceAsync([old]); using var cancelled = new CancellationTokenSource();
        var pending = new CancelDuringEnumeration([new MediaFileRecord { FullPath = temp.Combine("new.JPG"), FileName = "new.JPG", Extension = ".JPG", LastWriteTimeUtc = old.LastWriteTimeUtc, Category = FileCategory.Jpeg }, old], cancelled);
        await Assert.ThrowsAsync<OperationCanceledException>(() => repository.ReplaceAsync(pending, cancelled.Token));
        var restored = await repository.LoadAsync(); Assert.HasCount(1, restored); Assert.AreEqual(old.FullPath, restored[0].FullPath);
        await repository.ReplaceAsync([old]); Assert.HasCount(1, await repository.LoadAsync());
    }

    private sealed class CancelDuringEnumeration(IReadOnlyList<MediaFileRecord> items, CancellationTokenSource source) : IReadOnlyList<MediaFileRecord>
    {
        public int Count => items.Count; public MediaFileRecord this[int index] => items[index];
        public IEnumerator<MediaFileRecord> GetEnumerator() { yield return items[0]; source.Cancel(); yield return items[1]; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
