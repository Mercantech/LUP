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

public class GitHubPrivacyExportTests
{
    [Fact]
    public async Task Export_includes_only_own_accounts_with_all_saved_public_fields()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var owner = Guid.NewGuid();
        db.GitHubAccountProfiles.AddRange(
            new GitHubAccountProfile { UserSub = owner, GitHubId = 11, AuthEmail = "mine@example.org",
                PublicProfileJson = """{"id":11,"login":"elev","public_repos":7}""" },
            new GitHubAccountProfile { UserSub = owner, GitHubId = 12 },
            new GitHubAccountProfile { UserSub = Guid.NewGuid(), GitHubId = 13, AuthEmail = "anden@example.org" });
        await db.SaveChangesAsync();
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", owner.ToString())], "test")) };
        var controller = new PrivacyController(db) { ControllerContext = new ControllerContext { HttpContext = http } };

        var file = Assert.IsType<FileContentResult>(await controller.Export(default));
        using var json = JsonDocument.Parse(file.FileContents);
        var accounts = json.RootElement.GetProperty("PlatformRecords").GetProperty("githubAccounts").EnumerateArray().ToArray();
        Assert.Equal(new long[] { 11, 12 }, accounts.Select(account => account.GetProperty("GitHubId").GetInt64()));
        Assert.Equal("mine@example.org", accounts[0].GetProperty("AuthEmail").GetString());
        Assert.Equal(7, accounts[0].GetProperty("publicProfile").GetProperty("public_repos").GetInt32());
        Assert.Equal(JsonValueKind.Null, accounts[1].GetProperty("publicProfile").ValueKind);
    }
}
