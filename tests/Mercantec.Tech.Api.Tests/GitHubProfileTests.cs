using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed class GitHubProfileTests : IAsyncLifetime
{
    private readonly Guid alice = Guid.NewGuid();
    private readonly Guid bob = Guid.NewGuid();
    private readonly string path = Path.Combine(Path.GetTempPath(), $"github-profiles-{Guid.NewGuid():N}.db");
    private readonly Dictionary<Guid, object> links = [];
    private readonly DateTimeOffset linkedAt = DateTimeOffset.UtcNow.AddDays(-3);
    private Func<long, Task<HttpResponseMessage>> publicProfile = id => Task.FromResult(Json(new
        { id, login = $"login-{id}", name = "Anja", public_repos = 4 }));
    private int publicCalls;

    public async Task InitializeAsync()
    {
        await using var db = Open();
        await db.Database.EnsureCreatedAsync();
    }

    public Task DisposeAsync()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" })
            File.Delete(path + suffix);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Verified_links_are_persisted_with_public_data_and_reconciled_independently_of_the_login_method()
    {
        links[alice] = new { sub = alice, accounts = new[] { Link("27"), Link("31") } };
        var first = await Sync(alice);
        Assert.Equal(new long[] { 27, 31 }, first.Accounts.Select(x => x.Id));
        Assert.False(first.PublicProfileUnavailable);
        Assert.Equal("login-27", first.Accounts[0].Login);
        await Sync(alice, refresh: true);
        Assert.Equal(2, publicCalls);

        await using (var db = Open())
        {
            var rows = await db.GitHubAccountProfiles.ToListAsync();
            Assert.All(rows, row =>
            {
                Assert.Equal("auth-mail@example.org", row.AuthEmail);
                Assert.Equal("auth-login", row.AuthLogin);
                Assert.Equal(linkedAt, row.LinkedAtUtc);
                Assert.Equal(linkedAt.AddDays(1), row.LastUsedAtUtc);
                Assert.Equal(4, JsonDocument.Parse(row.PublicProfileJson!).RootElement.GetProperty("public_repos").GetInt32());
                row.LastProfileAttemptAtUtc = row.ProfileUpdatedAtUtc = DateTimeOffset.UtcNow.AddMinutes(-10);
            });
            await db.SaveChangesAsync();
            Assert.Empty(Ok(await Controller(db, bob).Get(default)).Accounts);
        }
        links[alice] = new { sub = alice, accounts = new[] { Link("27") } };
        Assert.Single((await Sync(alice)).Accounts);
        Assert.Equal(2, publicCalls);
        publicProfile = id => Task.FromResult(Json(new { id, login = "new-login", name = (string?)null }));
        Assert.Equal("new-login", (await Sync(alice, refresh: true)).Accounts.Single().Login);
        Assert.Equal(3, publicCalls);
        links[alice] = new { sub = alice, accounts = Array.Empty<object>() };
        Assert.Empty((await Sync(alice)).Accounts);
    }

    [Fact]
    public async Task Malformed_or_unavailable_Auth_never_removes_the_previous_verified_snapshot()
    {
        links[alice] = new { sub = alice, accounts = new[] { Link("27") } };
        await Sync(alice);
        object[] invalid =
        [
            new { sub = bob, accounts = Array.Empty<object>() }, new { sub = alice },
            new { sub = alice, accounts = new[] { Link("not-an-id") } },
            new { sub = alice, accounts = new[] { Link("27"), Link("27") } },
            new { sub = alice, accounts = new[] { new { id = "27" } } },
            HttpStatusCode.ServiceUnavailable
        ];
        foreach (var response in invalid)
        {
            links[alice] = response;
            await using var db = Open();
            var result = await Controller(db, alice).Sync(default);
            Assert.Equal(503, Assert.IsType<StatusCodeResult>(result.Result).StatusCode);
            Assert.Equal(27, Ok(await Controller(db, alice).Get(default)).Accounts.Single().Id);
        }
    }

    [Fact]
    public async Task A_failed_or_mismatched_public_profile_cannot_replace_cached_public_or_Auth_data()
    {
        links[alice] = new { sub = alice, accounts = new[] { Link("27") } };
        await Sync(alice);
        await using (var db = Open())
        {
            var saved = await db.GitHubAccountProfiles.SingleAsync();
            saved.ProfileUpdatedAtUtc = saved.LastProfileAttemptAtUtc = DateTimeOffset.UtcNow.AddDays(-2);
            await db.SaveChangesAsync();
        }
        links[alice] = new { sub = alice, accounts = new[] { Link("27"), Link("31") } };
        publicProfile = id => Task.FromResult(id == 27 ? Json(new { id = 111, login = "wrong" }) :
            new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        var state = await Sync(alice);
        Assert.True(state.PublicProfileUnavailable);
        Assert.Equal("login-27", state.Accounts[0].Login);
        Assert.Equal("auth-login", state.Accounts[1].Login);
        Assert.Null(state.Accounts[1].ProfileUpdatedAtUtc);
    }

    [Fact]
    public async Task A_transferred_account_is_removed_from_the_old_owner_even_if_their_public_lookup_finishes_late()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        publicProfile = async id =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                started.SetResult();
                await finish.Task.WaitAsync(TimeSpan.FromSeconds(8));
                return Json(new { id, login = "old-login" });
            }
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        };
        links[alice] = new { sub = alice, accounts = new[] { Link("27") } };
        var previousOwner = Sync(alice);
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(8));
            links[bob] = new { sub = bob, accounts = new[] { new { id = "27", linkedAtUtc = DateTimeOffset.UtcNow, login = "new-login" } } };
            Assert.Equal("new-login", (await Sync(bob)).Accounts.Single().Login);
        }
        finally
        {
            finish.TrySetResult();
        }
        Assert.Empty((await previousOwner).Accounts);
        await using var fresh = Open();
        var saved = await fresh.GitHubAccountProfiles.SingleAsync();
        Assert.Equal(bob, saved.UserSub);
        Assert.Null(saved.AuthEmail);
        Assert.Null(saved.LastUsedAtUtc);
        Assert.Null(saved.PublicProfileJson);
    }

    [Fact]
    public async Task A_subject_guard_or_bearer_failure_prevents_synchronization()
    {
        await using var db = Open();
        var controller = Controller(db, alice);
        controller.Request.Headers[ProfileNameRules.SubjectHeader] = bob.ToString();
        Assert.IsType<ConflictResult>((await controller.Sync(default)).Result);
        controller.Request.Headers.Remove(ProfileNameRules.SubjectHeader);
        Assert.IsType<ConflictResult>((await controller.Sync(default)).Result);
        controller.Request.Headers[ProfileNameRules.SubjectHeader] = alice.ToString();
        controller.Request.Headers.Remove("Authorization");
        Assert.IsType<UnauthorizedResult>((await controller.Sync(default)).Result);
        controller.HttpContext.User = new ClaimsPrincipal();
        Assert.IsType<UnauthorizedResult>((await controller.Get(default)).Result);
    }

    private object Link(string id) => new
    {
        id, login = "auth-login", email = "auth-mail@example.org", linkedAtUtc = linkedAt,
        lastUsedAtUtc = linkedAt.AddDays(1)
    };

    private async Task<GitHubProfileState> Sync(Guid sub, bool refresh = false)
    {
        await using var db = Open();
        return Ok(await Controller(db, sub).Sync(default, refresh));
    }

    private AppDbContext Open() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlite($"Data Source={path};Pooling=False").Options);

    private GitHubProfileController Controller(AppDbContext db, Guid sub)
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", sub.ToString()), new Claim("login_method", "microsoft")], "test"))
        };
        context.Request.Headers.Authorization = "Bearer fake-local-token";
        context.Request.Headers[ProfileNameRules.SubjectHeader] = sub.ToString();
        var sources = new GitHubProfileSources(new FakeClients(async (client, request) =>
        {
            if (client == GitHubProfileSources.AuthClient)
            {
                Assert.Equal("Bearer fake-local-token", request.Headers.Authorization?.ToString());
                Assert.Equal("/api/me/github-accounts", request.RequestUri!.AbsolutePath);
                return links[sub] is HttpStatusCode error ? new HttpResponseMessage(error) : Json(links[sub]);
            }
            Assert.Equal(GitHubProfileSources.PublicClient, client);
            Assert.Null(request.Headers.Authorization);
            Assert.StartsWith("/user/", request.RequestUri!.AbsolutePath);
            Interlocked.Increment(ref publicCalls);
            return await publicProfile(long.Parse(request.RequestUri.Segments.Last()));
        }));
        return new GitHubProfileController(db, sources) { ControllerContext = new() { HttpContext = context } };
    }

    private static GitHubProfileState Ok(ActionResult<GitHubProfileState> result) =>
        Assert.IsType<GitHubProfileState>(Assert.IsType<OkObjectResult>(result.Result).Value);

    private static HttpResponseMessage Json(object data) => new(HttpStatusCode.OK) { Content = JsonContent.Create(data) };

    private sealed class FakeClients(Func<string, HttpRequestMessage, Task<HttpResponseMessage>> send) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new Handler(request => send(name, request)))
            { BaseAddress = new Uri("https://example.invalid/") };
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(request);
    }
}
