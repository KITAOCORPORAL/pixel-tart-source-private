using Microsoft.Data.Sqlite;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Database;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class ProjectHistoryReadTests
{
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
