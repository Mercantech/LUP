using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Ctf.Labs;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Mercantec.Tech.Api.Tests;

public sealed class CtfLabsTests
{
    private static readonly string Digest = "sha256:" + new string('b', 64);
    private static readonly string Commit = "https://github.com/Test/CTF/commit/" + new string('a', 40);

    [Fact]
    public void Rules_restrict_exceptions_and_pin_sources_to_a_specific_version()
    {
        Assert.True(CtfLabRules.TryDomains("", out var none));
        Assert.Empty(none);
        Assert.True(CtfLabRules.TryDomains("data.example.org, Data.Example.org", out var hosts));
        Assert.Equal(["data.example.org"], hosts);
        foreach (var host in new[] { "https://example.org", "localhost", "*.example.org", "example.org/path", "example.local", "127.0.0.1" })
            Assert.False(CtfLabRules.TryDomains(host, out _));
        Assert.True(CtfLabRules.ValidDigest(Digest));
        Assert.False(CtfLabRules.ValidDigest("demo:latest"));
        Assert.True(CtfLabRules.ValidCommit(Commit));
        Assert.False(CtfLabRules.ValidCommit(Commit + "?other"));
        Assert.False(CtfLabRules.ValidCommit("https://github.com/Test/CTF/tree/main"));
        Assert.False(CtfLabRules.ValidCommit(Commit.Replace("github.com", "github.com.example.org")));

        static bool Archive(params string[] files)
        {
            using var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                foreach (var file in files)
                {
                    using var entry = zip.CreateEntry(file).Open();
                    entry.WriteByte(1);
                }
            stream.Position = 0;
            return CtfLabRules.ValidZip(stream);
        }
        Assert.True(Archive("Dockerfile", "assets/diagram.png"));
        Assert.False(Archive("other.txt"));
        Assert.False(Archive("Dockerfile", "../other"));
        Assert.False(Archive("Dockerfile", "dockerfile"));
    }

    [Fact]
    public void Settings_cap_extensions_and_use_separate_retention_clocks()
    {
        var p = new CtfLabSettings();
        var now = DateTime.UtcNow;
        Assert.True(CtfLabRules.ValidSettings(p));
        Assert.Equal((60, 30, 10, 1, 30, 90, 100),
            (p.LifetimeMinutes, p.ExtensionMinutes, p.WarningMinutes, p.BackupMinutes, p.CompetitionDays, p.PracticeDays, p.Capacity));
        Assert.Equal(now.AddMinutes(70), CtfLabRules.Limit(now.AddMinutes(90), now.AddMinutes(70)));
        var row = new CtfLabSession { State = "stopped", LastActivityUtc = now };
        Assert.Equal(now.AddDays(90), CtfLabRules.DeleteAfter(row, p));
        row.DeadlineUtc = now.AddDays(2);
        Assert.Equal(now.AddDays(32), CtfLabRules.DeleteAfter(row, p));
        row.State = "stopping";
        Assert.Equal(now.AddDays(32), CtfLabRules.DeleteAfter(row, p));
        row.State = "active";
        row.DeadlineUtc = null;
        Assert.Null(CtfLabRules.DeleteAfter(row, p));
        p.WarningMinutes = 60;
        Assert.False(CtfLabRules.ValidSettings(p));
    }

    private sealed class FakeRunner : HttpMessageHandler, IHttpClientFactory
    {
        internal readonly List<string> Calls = [];
        public HttpClient CreateClient(string name) => new(this, false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("private.example.org", request.RequestUri!.Host);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            var path = request.RequestUri.AbsolutePath;
            Calls.Add(path);
            var closed = path.EndsWith("/stop");
            var remote = new CtfLabRemote(closed ? "closed" : "ready", DateTime.UtcNow, false, DateTime.UtcNow);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = path.EndsWith("/tickets") ? JsonContent.Create(new CtfLabTicket(new string('t', 48))) : JsonContent.Create(remote)
            });
        }
    }

    private static IConfiguration Config(Guid manager, bool ready = true) => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?>
        {
            ["Ctf:ManagerSubs"] = manager.ToString(),
            ["Ctf:Labs:ControllerUrl"] = "https://private.example.org",
            ["Ctf:Labs:AccessOrigin"] = "https://isolated.example.org",
            ["Ctf:Labs:ControllerToken"] = ready ? new string('z', 40) : null
        }).Build();

    private static T As<T>(T controller, Guid user) where T : ControllerBase
    {
        controller.ControllerContext = new() { HttpContext = new DefaultHttpContext
        {
            User = new(new ClaimsIdentity([new Claim("sub", user.ToString())], "test"))
        }};
        return controller;
    }

    [Fact]
    public async Task Only_named_reviewer_can_approve_requested_services_and_missing_runner_fails_closed()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var manager = Guid.NewGuid();
        var user = Guid.NewGuid();
        var config = Config(manager, false);
        var remote = new FakeRunner();
        var runner = new CtfLabRunner(remote, config, NullLogger<CtfLabRunner>.Instance);
        var labs = new CtfLabService(db, runner);
        var author = As(new CtfLabsController(db, config, null!, runner, labs), user);
        var admin = As(new CtfLabsController(db, config, null!, runner, labs), manager);
        Assert.IsType<OkObjectResult>(await author.Submit("Test", "Demo", Commit, "data.example.org", null, default));
        var version = await db.CtfLabVersions.SingleAsync();
        Assert.Equal("pending", version.State);
        var approve = new CtfLabApproval(true, "ok", Digest, ["data.example.org"]);
        Assert.IsType<ForbidResult>(await author.Review(version.Id, approve, default));
        Assert.IsType<BadRequestObjectResult>(await admin.Review(version.Id, approve with { Domains = ["other.example.org"] }, default));
        Assert.IsType<NoContentResult>(await admin.Review(version.Id, approve, default));
        Assert.Equal("data.example.org", version.ApprovedDomains);
        Assert.IsType<ConflictObjectResult>(await admin.Review(version.Id, approve, default));
        Assert.IsType<ForbidResult>(await author.Configure(new(), default));
        Assert.IsType<NoContentResult>(await admin.Configure(new() { Capacity = 48 }, default));
        Assert.Equal(48, (await db.CtfLabPolicies.AsNoTracking().SingleAsync()).Capacity);
        var controller = As(new CtfLabsSessionsController(labs, runner), user);
        var result = await controller.Change(Guid.NewGuid(), "start", false, null, null, default);
        Assert.Equal(503, Assert.IsType<ObjectResult>(result).StatusCode);
        Assert.Empty(remote.Calls);
    }

    [Fact]
    public async Task Team_shares_one_session_rechecks_membership_and_keeps_final_copy()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var other = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var game = new CtfEvent { Id = Guid.NewGuid(), TeamMode = true, MinTeamSize = 1, MaxTeamSize = 2,
            StartsAtUtc = now.AddHours(-1), EndsAtUtc = now.AddMinutes(70) };
        var team = new CtfTeam { Id = Guid.NewGuid(), EventId = game.Id, Name = "Nord", NameKey = "NORD" };
        var lab = new CtfLabVersion { State = "approved", ImageDigest = Digest };
        var author = Guid.NewGuid();
        var version = new CtfVersion { Id = Guid.NewGuid(), Challenge = new() { Id = Guid.NewGuid(), AuthorSub = author },
            AuthorSub = author, Approved = true, LabWeb = true, LabTerminal = true, Title = "CSV", LabVersionId = lab.Id };
        var activity = new CtfActivity { Id = Guid.NewGuid(), EventId = game.Id, VersionId = version.Id, ChallengeId = version.Challenge.Id };
        db.AddRange(game, team, lab, version, activity);
        foreach (var sub in new[] { first, second })
        {
            db.CtfProfiles.Add(new() { UserSub = sub, Alias = sub.ToString("N")[..8], AliasKey = sub.ToString("N")[..8] });
            db.CtfEventMembers.Add(new() { Id = Guid.NewGuid(), TeamId = team.Id, EventId = game.Id, UserSub = sub, JoinedAtUtc = now });
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var fake = new FakeRunner();
        var runner = new CtfLabRunner(fake, Config(author), NullLogger<CtfLabRunner>.Instance);
        var labs = new CtfLabService(db, runner);
        var access = await labs.Access(first, activity.Id, false, default);
        Assert.NotNull(access);
        Assert.True(await labs.Enqueue(access, first, default));
        Assert.True(await labs.Enqueue((await labs.Access(second, activity.Id, false, default))!, second, default));
        var workspace = Assert.Single(await labs.Due(default));
        await labs.Refresh(workspace, default);
        var row = await db.CtfLabSessions.SingleAsync();
        Assert.Equal("active", row.State);
        Assert.True(await labs.CheckConnection(row.SessionId, first, "web", default));
        Assert.True(await labs.CheckConnection(row.SessionId, second, "terminal", default));
        Assert.False(await labs.CheckConnection(row.SessionId, other, "terminal", default));
        var link = await labs.Ticket(row.SessionId, first, "web", default);
        Assert.StartsWith("https://isolated.example.org/open#", link!.Url);
        var expiry = row.ExpiresUtc;
        Assert.True(await labs.Change(access, row.SessionId, "extend", expiry, default));
        Assert.Equal(game.EndsAtUtc, row.ExpiresUtc);
        Assert.False(await labs.Change(access, row.SessionId, "extend", expiry, default));
        Assert.True(await labs.Change(access, row.SessionId, "save", null, default));
        (await db.CtfEventMembers.SingleAsync(m => m.UserSub == first)).LeftAtUtc = now.AddSeconds(1);
        await db.SaveChangesAsync();
        Assert.False(await labs.CheckConnection(row.SessionId, first, "terminal", default));
        Assert.True(await labs.CheckConnection(row.SessionId, second, "web", default));
        row.NextAttemptUtc = null;
        row.ExpiresUtc = now.AddSeconds(-1);
        await db.SaveChangesAsync();
        await labs.Refresh(workspace, default);
        Assert.Equal("stopped", row.State);
        Assert.False(await labs.CheckConnection(row.SessionId, second, "web", default));
        Assert.NotNull(await labs.CanDownload(second, row.Id, default));
        Assert.Null(await labs.CanDownload(first, row.Id, default));
        var files = Assert.Single(await labs.AccessibleFiles(second, new(), default));
        Assert.Equal("CSV", files.Title);
        Assert.Equal(game.EndsAtUtc.AddDays(30), files.DeleteAfterUtc);
    }

    [Fact]
    public async Task One_hundred_ready_workspaces_hold_the_limit_until_a_slot_is_released()
    {
        // This verifies the queue contract against SQLite and a fake HTTP handler.
        // It cannot measure Docker startup, container isolation or host capacity.
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var now = DateTime.UtcNow;
        var lab = new CtfLabVersion { State = "approved", ImageDigest = Digest };
        var version = new CtfVersion { Id = Guid.NewGuid(), Challenge = new() { Id = Guid.NewGuid() },
            Approved = true, LabWeb = true, LabTerminal = true, LabVersionId = lab.Id };
        var activity = new CtfActivity { Id = Guid.NewGuid(), VersionId = version.Id, ChallengeId = version.Challenge.Id, FrozenPoints = 100 };
        db.AddRange(lab, version, activity);
        for (var i = 0; i < 101; i++)
        {
            var owner = Guid.NewGuid();
            db.CtfProfiles.Add(new() { UserSub = owner, Alias = $"P{i}", AliasKey = $"P{i}" });
            db.CtfLabSessions.Add(new()
            {
                Kind = "practice", ActivityId = activity.Id, OwnerId = owner, RequestedBySub = owner,
                LabVersionId = lab.Id, RequestedUtc = now.AddSeconds(i - 101), LastActivityUtc = now
            });
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var fake = new FakeRunner();
        var labs = new CtfLabService(db, new CtfLabRunner(fake, Config(Guid.NewGuid()), NullLogger<CtfLabRunner>.Instance));
        var firstWave = await labs.Due(default);
        Assert.Equal(100, firstWave.Length);
        Assert.Equal(100, await db.CtfLabSessions.CountAsync(row => row.State == "starting"));
        var waiting = await db.CtfLabSessions.SingleAsync(row => row.State == "queued");
        Assert.Equal(now.AddSeconds(-1), waiting.RequestedUtc);
        foreach (var id in firstWave)
        {
            db.ChangeTracker.Clear();
            await labs.Refresh(id, default);
        }
        Assert.Equal(100, await db.CtfLabSessions.CountAsync(row => row.State == "active"));
        Assert.Equal(100, fake.Calls.Distinct().Count());
        Assert.DoesNotContain(waiting.Id, await labs.Due(default));

        var first = await db.CtfLabSessions.SingleAsync(r => r.Id == firstWave[0]);
        first.NextAttemptUtc = null;
        first.ExpiresUtc = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
        await labs.Refresh(first.Id, default);
        Assert.Equal("stopped", first.State);
        db.ChangeTracker.Clear();
        Assert.Contains(waiting.Id, await labs.Due(default));
        await labs.Refresh(waiting.Id, default);
        Assert.Equal(100, await db.CtfLabSessions.CountAsync(r => r.State == "active"));
        Assert.Equal(0, await db.CtfLabSessions.CountAsync(r => r.State == "queued"));
        Assert.Equal("active", (await db.CtfLabSessions.SingleAsync(r => r.Id == waiting.Id)).State);
    }
}
