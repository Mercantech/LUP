using System.Security.Claims;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed class EasterHuntPrivacyTests
{
    [Fact]
    public async Task Export_contains_only_own_eggs_and_the_spawn_state()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        var mine = new EasterHuntEncounter { Id = Guid.NewGuid(), UserSub = owner, Month = "2026-12", Rarity = "rare", Points = 3,
            IssuedAtUnixSeconds = 100, ExpiresAtUnixSeconds = 700, ClaimedAtUnixSeconds = 110 };
        db.EasterHuntEncounters.AddRange(mine,
            new EasterHuntEncounter { Id = Guid.NewGuid(), UserSub = other, Month = "2026-12", Rarity = "golden", Points = 20 });
        db.EasterHuntPlayers.AddRange(new EasterHuntPlayer { UserSub = owner, ActiveEncounterId = mine.Id, NextSpawnAtUnixSeconds = 220 },
            new EasterHuntPlayer { UserSub = other });
        await db.SaveChangesAsync();
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", owner.ToString())], "test")) };
        var controller = new PrivacyController(db) { ControllerContext = new ControllerContext { HttpContext = http } };

        var file = Assert.IsType<FileContentResult>(await controller.Export(default));
        using var json = JsonDocument.Parse(file.FileContents);
        var records = json.RootElement.GetProperty("PlatformRecords");
        var egg = Assert.Single(records.GetProperty("easterHuntEncounters").EnumerateArray());
        Assert.Equal(mine.Id, egg.GetProperty("Id").GetGuid());
        Assert.Equal(3, egg.GetProperty("Points").GetInt32());
        Assert.Equal(110, egg.GetProperty("ClaimedAtUnixSeconds").GetInt64());
        Assert.Equal(220, records.GetProperty("easterHuntPlayer").GetProperty("NextSpawnAtUnixSeconds").GetInt64());
        Assert.DoesNotContain(other.ToString(), System.Text.Encoding.UTF8.GetString(file.FileContents));
    }
}
