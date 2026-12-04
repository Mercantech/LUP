using System.Text.RegularExpressions;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Mercantec.Tech.Api.Tests;

public sealed class ArcadeGamesMigrationTests
{
    private const string PreviousMigration = "20261204133000_ArcadeSnakeLeaderboard";
    private const string CurrentMigration = "20261204170000_ArcadeGameLeaderboards";

    [Fact]
    public void PostgreSqlUpgradeCreatesOnlyTheNewArcadeTableAndProfileCascadeAndSnapshotMatchesRuntimeModel()
    {
        using var db = PostgreSql();
        Assert.False(db.Database.HasPendingModelChanges());
        var script = db.GetService<IMigrator>().GenerateScript(PreviousMigration, CurrentMigration,
            MigrationsSqlGenerationOptions.Idempotent);

        Assert.Matches(@"CREATE TABLE ""?arcade_game_runs""?\s*\(", script);
        Assert.Contains("FOREIGN KEY (\"PublishedProfileSub\") REFERENCES profile_names (\"UserSub\") ON DELETE CASCADE", script);
        Assert.Contains("IX_arcade_game_runs_UserSub_Game_CreatedAtUtc", script);
        Assert.Contains("IX_arcade_game_runs_Game_RulesVersion_Score_DurationMs", script);
        Assert.Contains("IX_arcade_game_runs_PublishedProfileSub", script);
        Assert.DoesNotContain("ALTER TABLE", script);
        Assert.DoesNotContain("DROP TABLE", script);
        Assert.DoesNotContain("UPDATE ", script);
        Assert.DoesNotMatch(@"CREATE TABLE (?:IF NOT EXISTS )?""?(?:arcade_snake_runs|profile_names)""?\s*\(", script);

        var migration = new ArcadeGameLeaderboards();
        var table = Assert.Single(migration.UpOperations.OfType<CreateTableOperation>());
        Assert.Equal("arcade_game_runs", table.Name);
        var profileKey = Assert.Single(table.ForeignKeys);
        Assert.Equal("profile_names", profileKey.PrincipalTable);
        Assert.Equal(ReferentialAction.Cascade, profileKey.OnDelete);
        Assert.All(migration.UpOperations, operation => Assert.True(operation switch
        {
            CreateTableOperation create => create.Name == "arcade_game_runs",
            CreateIndexOperation index => index.Table == "arcade_game_runs",
            _ => false
        }));
    }

    [Fact]
    public void PostgreSqlRollbackDropsOnlyTheNewTableAndPreservesSnakeAndProfileTables()
    {
        using var db = PostgreSql();
        var script = db.GetService<IMigrator>().GenerateScript(CurrentMigration, PreviousMigration,
            MigrationsSqlGenerationOptions.Idempotent);

        var drops = Regex.Matches(script, @"DROP TABLE\s+""?([a-z_]+)""?\s*;");
        Assert.Single(drops);
        Assert.Equal("arcade_game_runs", drops[0].Groups[1].Value);
        Assert.DoesNotMatch(@"(?:DROP|ALTER|TRUNCATE) TABLE\s+""?(?:arcade_snake_runs|profile_names)""?", script);
        Assert.DoesNotContain("ALTER TABLE", script);
        Assert.DoesNotContain("CREATE TABLE arcade_game_runs", script);

        var operation = Assert.IsType<DropTableOperation>(Assert.Single(new ArcadeGameLeaderboards().DownOperations));
        Assert.Equal("arcade_game_runs", operation.Name);
    }

    // Generating SQL and comparing the Npgsql model are offline operations: no database is opened.
    private static AppDbContext PostgreSql() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseNpgsql("Host=localhost;Database=migration_test;Username=test;Password=test").Options);
}
