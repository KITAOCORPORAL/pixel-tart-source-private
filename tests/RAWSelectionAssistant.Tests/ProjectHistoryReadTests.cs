using Microsoft.Data.Sqlite;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Database;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class ProjectHistoryReadTests
{
    [TestMethod]
    public async Task ReusedSelectionParametersKeepOriginalOrderNullNumbersAndDuplicateNames()
    {
        using var temp = new TempDirectory();
        var db = new PixelTartDatabase(temp.Combine("batch.db"));
        Assert.IsTrue((await new DatabaseMigrator(db, new DatabaseBackupService(db, temp.Combine("backups"))).MigrateAsync()).Success);
        var project = new PhotoProjectRecord { Name = "batch", SelectionInputs = ["DSC0001.jpg", "FRAME.tif", "1.ARW", "FRAME.tif", "9999999999999999999999999.jpg"] };
        var repo = new SqliteProjectRepository(db);
        await repo.UpsertAsync(project);
        await repo.UpsertAsync(project);
        var row = (await repo.ListAsync()).Single();
        CollectionAssert.AreEqual(project.SelectionInputs, row.SelectionInputs);
        Assert.AreEqual(3, row.SelectionCount);
        await using var connection = await db.OpenConnectionAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT NumericId FROM SelectionInputs ORDER BY rowid";
        await using var reader = await cmd.ExecuteReaderAsync();
        foreach (long? expected in new long?[] { 1, null, 1, null, null })
        {
            Assert.IsTrue(await reader.ReadAsync());
            Assert.AreEqual(expected, reader.IsDBNull(0) ? (long?)null : reader.GetInt64(0));
        }
        Assert.IsFalse(await reader.ReadAsync());
    }

    [TestMethod]
    public async Task ReopenCountsDistinctLocalNumbersButRetainsTwoSameNameOnlineImages()
    {
        using var temp = new TempDirectory();
        var db = new PixelTartDatabase(temp.Combine("counts.db"));
        Assert.IsTrue((await new DatabaseMigrator(db, new DatabaseBackupService(db, temp.Combine("backups"))).MigrateAsync()).Success);
        var repo = new SqliteProjectRepository(db);
        var online = new PhotoProjectRecord { Name = "Same", SourceOnlineSelectionProjectId = Guid.NewGuid(), SelectionInputs = ["FRAME.tif", "FRAME.tif"] };
        var local = new PhotoProjectRecord { Name = "Same", SelectionInputs = ["DSC0001.jpg", "1.ARW", "Other.jpg", "other.tif"] };
        await repo.UpsertAsync(online);
        await repo.UpsertAsync(local);
        var rows = await new SqliteProjectRepository(new PixelTartDatabase(db.DatabasePath)).ListAsync();
        Assert.AreEqual(2, rows.Single(p => p.Id == online.Id).SelectionCount);
        Assert.AreEqual(2, rows.Single(p => p.Id == local.Id).SelectionCount);
        Assert.AreEqual(4, rows.Single(p => p.Id == local.Id).SelectionInputs.Count);
    }

    [TestMethod]
    public async Task SetHydrationPreservesProjectIdentityOrderingDuplicatesAndArchivedIsolation()
    {
        using var temp = new TempDirectory();
        var db = new PixelTartDatabase(temp.Combine("history.db"));
        var migrated = await new DatabaseMigrator(db, new DatabaseBackupService(db, temp.Combine("backups"))).MigrateAsync();
        Assert.IsTrue(migrated.Success);
        var repository = new SqliteProjectRepository(db);
        var first = new PhotoProjectRecord { Name = "Same", SourceOnlineSelectionProjectId = Guid.NewGuid(),
            SourceDirectories = ["z/source", "a/source", "z/source"], SelectionInputs = ["FRAME.JPG", "FRAME.JPG", "OTHER.JPG"] };
        var second = new PhotoProjectRecord { Name = "Same", SourceDirectories = ["second/source"], SelectionInputs = [] };
        var archived = new PhotoProjectRecord { Name = "Archived", SourceDirectories = ["archived/source"], SelectionInputs = ["ARCHIVED.JPG"] };
        await repository.UpsertAsync(first); await repository.UpsertAsync(second); await repository.UpsertAsync(archived);
        await using (var con = await db.OpenConnectionAsync(write: true))
        await using (var command = con.CreateCommand())
        {
            command.CommandText = "UPDATE Projects SET UpdatedAt=$newer WHERE Id=$second; UPDATE Projects SET IsArchived=1 WHERE Id=$archived;";
            command.Parameters.AddWithValue("$newer", DateTimeOffset.UtcNow.AddDays(1).ToString("O"));
            command.Parameters.AddWithValue("$second", second.Id.ToString("D"));
            command.Parameters.AddWithValue("$archived", archived.Id.ToString("D"));
            await command.ExecuteNonQueryAsync();
        }
        var rows = await new SqliteProjectRepository(new PixelTartDatabase(db.DatabasePath)).ListAsync();
        CollectionAssert.AreEqual(new[] { second.Id, first.Id }, rows.Select(x => x.Id).ToArray());
        var restored = rows.Single(x => x.Id == first.Id);
        Assert.AreEqual(first.SourceOnlineSelectionProjectId, restored.SourceOnlineSelectionProjectId);
        CollectionAssert.AreEqual(first.SourceDirectories, restored.SourceDirectories);
        CollectionAssert.AreEqual(first.SelectionInputs, restored.SelectionInputs);
        CollectionAssert.AreEqual(second.SourceDirectories, rows[0].SourceDirectories);
        Assert.IsEmpty(rows[0].SelectionInputs);
        Assert.IsFalse(rows.Any(x => x.Id == archived.Id));
    }

    [TestMethod]
    public async Task EmptyHistoryAndPreCancelledReadDoNotChangeDatabase()
    {
        using var temp = new TempDirectory();
        var db = new PixelTartDatabase(temp.Combine("empty.db"));
        Assert.IsTrue((await new DatabaseMigrator(db, new DatabaseBackupService(db, temp.Combine("backups"))).MigrateAsync()).Success);
        var repository = new SqliteProjectRepository(db);
        Assert.IsEmpty(await repository.ListAsync());
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => repository.ListAsync(cancelled.Token));
        Assert.IsEmpty(await repository.ListAsync());
    }
}
