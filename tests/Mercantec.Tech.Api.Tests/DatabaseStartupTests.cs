using Mercantec.Tech.Api.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;

namespace Mercantec.Tech.Api.Tests;

public sealed class DatabaseStartupTests
{
    [Fact]
    public async Task PreviewWorkerWaitsForApiHistoryWithoutCreatingTablesOrSeedingNotebooks()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=False";
        await using var api = new SqliteConnection(connectionString);
        await api.OpenAsync();
        await using var worker = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connectionString).Options);
        var history = worker.Database.GetService<IHistoryRepository>();
        var migrations = worker.Database.GetMigrations().ToArray();
        Assert.NotEmpty(migrations);

        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var startup = DatabaseStartup.InitializeAsync(worker, true, NullLogger.Instance, stop.Token);
        Assert.False(startup.IsCompleted);
        await using var command = api.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table'";
        Assert.Equal(0L, (long)(await command.ExecuteScalarAsync(stop.Token))!);

        command.CommandText = history.GetCreateScript() + string.Concat(migrations.Select(id =>
            history.GetInsertScript(new HistoryRow(id, "10.0.16"))));
        await command.ExecuteNonQueryAsync(stop.Token);
        await startup;
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table'";
        Assert.Equal(1L, (long)(await command.ExecuteScalarAsync(stop.Token))!);
    }

    [Fact]
    public async Task PreviewWorkerCanBeStoppedWhileWaitingForTheLastMigration()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        var history = db.Database.GetService<IHistoryRepository>();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = history.GetCreateScript() + string.Concat(db.Database.GetMigrations().SkipLast(1)
            .Select(id => history.GetInsertScript(new HistoryRow(id, "10.0.16"))));
        await command.ExecuteNonQueryAsync();
        using var stop = new CancellationTokenSource();
        var startup = DatabaseStartup.InitializeAsync(db, true, NullLogger.Instance, stop.Token);
        Assert.False(startup.IsCompleted);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => startup);
        Assert.Single(await db.Database.GetPendingMigrationsAsync());
    }
}
