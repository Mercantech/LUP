using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Api.Deployments;
using Mercantec.Tech.Contracts;
using Microsoft.Extensions.Configuration;

namespace Mercantec.Tech.Api.Tests;

public sealed class DokployReaderTests
{
    [Fact]
    public async Task Both_searches_are_paged_and_only_safe_fields_of_matching_services_are_shared()
    {
        using var provider = new Provider { Paged = true, CompleteOverview = true };
        var client = provider.Reader();
        var snapshots = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => client.InventoryAsync(default)));
        Assert.All(snapshots, x => Assert.Same(snapshots[0], x));
        Assert.False(snapshots[0].Complete);
        provider.Time.Advance(60);
        var result = await client.InventoryAsync(default);
        Assert.True(result.Complete);
        Assert.Equal(provider.Time.GetUtcNow(), result.FetchedAt);
        Assert.Equal(2, result.Services.Length);
        Assert.Equal(2, result.Services.Select(s => s.Key).Distinct().Count());
        foreach (var service in result.Services)
        {
            Assert.Equal("Mercantec-GHC/school-repo", service.Repository);
            Assert.Equal("main", service.Branch);
            Assert.Equal("production", service.Environment);
            Assert.Matches("^(application|compose)-[A-F0-9]+$", service.Key);
            Assert.Equal("error", service.Latest?.Status);
            Assert.Equal(5, service.Recent?.Length);
            Assert.Equal(service.Latest, service.Recent![0]);
            Assert.Equal(service.Recent[1], service.LastSuccess);
            Assert.Equal("done", service.LastSuccess?.Status);
            Assert.Equal(["https://example.org/", "https://example.org/demo"], service.Urls);
        }
        Assert.DoesNotContain("private-marker", JsonSerializer.Serialize(result));
        Assert.Equal(2, provider.Count("overview.services"));
        Assert.Equal(2, provider.Count("application.search"));
        Assert.Equal(2, provider.Count("compose.search"));
        Assert.Equal(2, provider.Count("application.one"));
        Assert.Equal(2, provider.Count("compose.one"));
        Assert.Equal(0, provider.Count("deployment."));
    }

    [Fact]
    public async Task Dashboard_orders_attempts_by_creation_and_searches_all_successes_by_completion()
    {
        static DateTimeOffset At(int minutes) => DateTimeOffset.UnixEpoch.AddMinutes(minutes);
        var previousSuccess = new DeploymentEvent("done", At(1), At(2), At(14), null);
        using var provider = new Provider
        {
            Timeline = [
                new("cancelled", null, null, At(6), null),
                new("done", At(7), At(8), At(11), null),
                previousSuccess,
                new("error", At(8), At(12), At(13), null),
                new("done", null, null, null, null),
                new("queued", At(10), null, null, null),
                new("running", null, At(9), null, null)
            ]
        };
        var snapshot = await provider.Reader().InventoryAsync(default);
        Assert.True(snapshot.Complete);
        Assert.Equal(2, snapshot.Services.Length);
        foreach (var service in snapshot.Services)
        {
            Assert.Equal("queued", service.Latest?.Status);
            var recent = Assert.IsType<DeploymentEvent[]>(service.Recent);
            Assert.Equal(["queued", "running", "error", "done", "cancelled"], recent.Select(e => e.Status));
            Assert.Equal([At(10), At(9), At(8), At(7), At(6)], recent.Select(e => e.AttemptTime()!.Value));
            Assert.Equal(previousSuccess, service.LastSuccess);
            Assert.Equal(At(14), service.LastSuccess?.ReleaseTime());
            Assert.Equal(At(9), recent[1].ReleaseTime());
            Assert.Equal(At(10), recent[0].ReleaseTime());
            Assert.DoesNotContain(previousSuccess, recent);
        }
        Assert.DoesNotContain("private-marker", JsonSerializer.Serialize(snapshot));
        Assert.Equal(0, provider.Count("deployment."));
    }

    [Fact]
    public async Task Undated_success_preserves_provider_status_but_is_not_a_dated_release()
    {
        using var provider = new Provider { Timeline = [new("done", null, null, null, null)] };
        var snapshot = await provider.Reader().InventoryAsync(default);
        Assert.All(snapshot.Services, service =>
        {
            Assert.Equal("done", service.Latest?.Status);
            Assert.Empty(Assert.IsType<DeploymentEvent[]>(service.Recent));
            Assert.Null(service.LastSuccess);
        });
    }

    [Theory]
    [InlineData("git@github.com:Mercantec-GHC/school-repo.git", true)]
    [InlineData("ssh://git@github.com/mercantec-ghc/school-repo.git", true)]
    [InlineData("https://GITHUB.COM/Mercantec-GHC/school-repo/", true)]
    [InlineData("https://github.com.evil.example/Mercantec-GHC/school-repo", false)]
    [InlineData("https://github.com/other/school-repo.git", false)]
    [InlineData("https://private-marker@github.com/Mercantec-GHC/school-repo", false)]
    [InlineData("https://github.com/Mercantec-GHC/school-repo?token=private-marker", false)]
    [InlineData("https://github.com/Mercantec-GHC/../school-repo", false)]
    public async Task Custom_git_requires_an_unambiguous_GitHub_origin(string url, bool accepted)
    {
        using var provider = new Provider { GitUrl = url };
        var snapshot = await provider.Reader().InventoryAsync(default);
        Assert.True(snapshot.Complete);
        Assert.Equal(accepted ? 2 : 1, snapshot.Services.Length);
        Assert.All(snapshot.Services, x => Assert.Equal("Mercantec-GHC/school-repo", x.Repository));
    }

    [Theory]
    [InlineData("application", "deployment.all?applicationId=private-marker")]
    [InlineData("compose", "deployment.allByCompose?composeId=private-marker")]
    public async Task Details_fetch_all_events_only_for_the_selected_service_and_never_expose_raw_errors(
        string kind, string path)
    {
        using var provider = new Provider();
        var client = provider.Reader();
        var service = (await client.InventoryAsync(default)).Services.Single(s => s.Key.StartsWith(kind));
        var events = await client.HistoryAsync(service, default);
        Assert.Equal(12, events.Length);
        Assert.Equal("error", events.First().Status);
        Assert.Contains("mislykkedes", events.First().Error);
        Assert.Equal("done", events.Last().Status);
        Assert.All(events.Skip(1), e => Assert.Null(e.Error));
        Assert.Equal(TimeSpan.FromSeconds(5), events.First().FinishedAt - events.First().StartedAt);
        Assert.DoesNotContain("private-marker", JsonSerializer.Serialize(events));
        Assert.Same(events, await client.HistoryAsync(service, default));
        Assert.Equal(1, provider.Count(path));
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.HistoryAsync(service with { Key = "compose-unlisted" }, default));
        Assert.Equal(1, provider.Count("deployment."));
        provider.Time.Advance(16);
        provider.Fail = "deployment.";
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => client.HistoryAsync(service, default));
        Assert.DoesNotContain("private-marker", error.ToString());
        Assert.Equal(2, provider.Count(path));
    }

    [Fact]
    public async Task Partial_errors_keep_known_matches_temporarily_and_retry_without_refetching_unrelated_services()
    {
        using var provider = new Provider();
        var client = provider.Reader();
        var first = await client.InventoryAsync(default);
        Assert.True(first.Complete);
        provider.Time.Advance(60);
        provider.Revision++;
        provider.Fail = "compose.one";
        var partial = await client.InventoryAsync(default);
        Assert.False(partial.Complete);
        Assert.Equal(first.Services.Select(s => s.Key), partial.Services.Select(s => s.Key));
        Assert.Equal(3, provider.Count("compose.one"));
        provider.Time.Advance(60);
        provider.Fail = "compose.search";
        var missingPage = await client.InventoryAsync(default);
        Assert.False(missingPage.Complete);
        Assert.Equal(2, missingPage.Services.Length);
        provider.Time.Advance(600);
        var expired = await client.InventoryAsync(default);
        Assert.False(expired.Complete);
        Assert.StartsWith("application-", Assert.Single(expired.Services).Key);
        provider.Time.Advance(60);
        provider.Fail = null;
        var recovered = await client.InventoryAsync(default);
        Assert.True(recovered.Complete);
        Assert.Equal(2, recovered.Services.Length);
    }

    [Fact]
    public async Task Large_inventory_warms_in_bounded_batches_then_only_fetches_changed_services()
    {
        using var provider = new Provider { Extra = 15, CompleteOverview = true };
        var client = provider.Reader();
        int Count() => provider.Count("application.one") + provider.Count("compose.one");
        Assert.False((await client.InventoryAsync(default)).Complete);
        Assert.Equal(5, Count());
        provider.Time.Advance(60);
        Assert.False((await client.InventoryAsync(default)).Complete);
        Assert.Equal(12, Count());
        provider.Time.Advance(60);
        var full = await client.InventoryAsync(default);
        Assert.True(full.Complete);
        Assert.Equal(2, full.Services.Length);
        Assert.Equal(19, Count());
        provider.Time.Advance(60);
        Assert.True((await client.InventoryAsync(default)).Complete);
        Assert.Equal(19, Count());
        provider.Time.Advance(60);
        provider.Revision++;
        Assert.True((await client.InventoryAsync(default)).Complete);
        Assert.Equal(21, Count());
    }

    [Fact]
    public async Task Inventory_with_113_candidates_reaches_complete_coverage_and_stays_complete()
    {
        using var provider = new Provider { Extra = 109, CompleteOverview = true };
        var client = provider.Reader();
        for (int round = 1; round <= 20; round++)
        {
            var before = provider.Count("");
            var snapshot = await client.InventoryAsync(default);
            Assert.InRange(provider.Count("") - before, 1, 8);
            Assert.Equal(round >= 17, snapshot.Complete);
            if (round >= 2) Assert.Equal(2, snapshot.Services.Length);
            provider.Time.Advance(60);
        }
        Assert.Equal(2, provider.Count("application.search"));
        Assert.Equal(1, provider.Count("compose.search"));
        for (int i = 0; i < 109; i++)
            Assert.True(provider.Requested($"application.one?applicationId=extra-{i}"));
    }

    [Fact]
    public async Task Every_third_overview_throttled_preserves_17_matches_and_eventually_covers_all_113_candidates()
    {
        using var provider = new Provider { Extra = 109, ExtraMatches = 15, CompleteOverview = true };
        var client = provider.Reader();
        DokployInventory? previous = null;
        for (int round = 1; round <= 31; round++)
        {
            provider.LimitOverview = round % 3 == 0;
            var before = provider.Count("");
            var snapshot = await client.InventoryAsync(default);
            if (provider.LimitOverview)
            {
                Assert.False(snapshot.Complete);
                Assert.Same(previous!.Services, snapshot.Services);
                Assert.Equal(previous.FetchedAt, snapshot.FetchedAt);
                if (round == 27)
                    await Assert.ThrowsAsync<HttpRequestException>(() =>
                        client.HistoryAsync(snapshot.Services.Single(s => s.Key.StartsWith("compose-")), default));
                Assert.Equal(1, provider.Count("") - before);
            }
            else
            {
                Assert.InRange(provider.Count("") - before, 1, 8);
                Assert.Equal(round >= 25, snapshot.Complete);
                if (round == 28)
                    Assert.Equal(12, (await client.HistoryAsync(
                        snapshot.Services.Single(s => s.Key.StartsWith("compose-")), default)).Length);
            }
            if (round >= 25) Assert.Equal(17, snapshot.Services.Length);
            previous = snapshot;
            provider.Time.Advance(60);
        }
        Assert.Equal(2, provider.Count("application.search"));
        Assert.Equal(1, provider.Count("compose.search"));
        Assert.Equal(1, provider.Count("deployment.allByCompose"));
        for (int i = 0; i < 109; i++)
            Assert.True(provider.Requested($"application.one?applicationId=extra-{i}"));
    }

    [Fact]
    public async Task Failed_overview_does_not_replace_the_index_or_extend_access_to_stale_history()
    {
        using var provider = new Provider { CompleteOverview = true };
        var client = provider.Reader();
        var known = await client.InventoryAsync(default);
        Assert.True(known.Complete);
        provider.Fail = "overview.services";
        provider.Time.Advance(59);
        Assert.Same(known, await client.InventoryAsync(default));
        provider.Time.Advance(1);
        var stale = await client.InventoryAsync(default);
        Assert.False(stale.Complete);
        Assert.Same(known.Services, stale.Services);
        Assert.Equal(2, provider.Count("overview.services"));
        provider.Time.Advance(3600);
        Assert.False((await client.InventoryAsync(default)).Complete);
        await Assert.ThrowsAsync<HttpRequestException>(() => client.HistoryAsync(known.Services[0], default));
        Assert.Equal(0, provider.Count("deployment."));
        Assert.Equal(1, provider.Count("application.search"));
        Assert.Equal(1, provider.Count("compose.search"));
        provider.Fail = null;
        provider.Time.Advance(60);
        Assert.True((await client.InventoryAsync(default)).Complete);
    }

    [Fact]
    public async Task Rate_limit_honours_retry_after_across_all_endpoints()
    {
        using var provider = new Provider { RateLimited = true };
        var client = provider.Reader();
        Assert.False((await client.InventoryAsync(default)).Complete);
        Assert.Equal(1, provider.Count(""));
        provider.Time.Advance(60);
        provider.RateLimited = false;
        Assert.False((await client.InventoryAsync(default)).Complete);
        Assert.Equal(1, provider.Count(""));
        provider.Time.Advance(31);
        Assert.True((await client.InventoryAsync(default)).Complete);
    }

    [Fact]
    public async Task Throttling_reduces_the_next_batch_and_index_reuse_preserves_capacity_until_the_service_set_changes()
    {
        using var provider = new Provider { Extra = 35, CompleteOverview = true, LimitAfter = 6 };
        var client = provider.Reader();
        var first = await client.InventoryAsync(default);
        Assert.False(first.Complete);
        Assert.Single(first.Services);
        var before = provider.Count("");
        provider.LimitAfter = int.MaxValue;
        provider.Time.Advance(91);
        var second = await client.InventoryAsync(default);
        Assert.False(second.Complete);
        Assert.Equal(6, provider.Count("") - before);
        Assert.Equal(1, provider.Count("application.search"));
        Assert.Equal(1, provider.Count("compose.search"));
        // A matching application puts its project's other services earlier in the queue.
        Assert.Equal(2, second.Services.Length);
        provider.Extra++;
        provider.Time.Advance(60);
        await client.InventoryAsync(default);
        Assert.Equal(2, provider.Count("application.search"));
        Assert.Equal(2, provider.Count("compose.search"));
    }

    [Fact]
    public async Task Ongoing_deployments_do_not_prevent_complete_coverage_or_starve_new_services()
    {
        using var provider = new Provider { Extra = 22, Running = true, CompleteOverview = true };
        var client = provider.Reader();
        for (int i = 0; i < 3; i++)
        {
            Assert.False((await client.InventoryAsync(default)).Complete);
            provider.Time.Advance(60);
        }
        for (int i = 0; i < 4; i++)
        {
            provider.Time.Advance(60);
            var result = await client.InventoryAsync(default);
            Assert.True(result.Complete);
            Assert.Equal(24, result.Services.Length);
            Assert.All(result.Services, s => Assert.Equal("running", s.Latest?.Status));
        }
    }

    [Fact]
    public async Task Broken_applications_do_not_block_discovery_of_compose_services()
    {
        using var provider = new Provider { Extra = 6, CompleteOverview = true, Fail = "application.one" };
        var client = provider.Reader();
        Assert.False((await client.InventoryAsync(default)).Complete);
        provider.Time.Advance(60);
        var snapshot = await client.InventoryAsync(default);
        Assert.False(snapshot.Complete);
        Assert.StartsWith("compose-", Assert.Single(snapshot.Services).Key);
    }

    [Fact]
    public async Task Restart_skips_only_fresh_unchanged_negatives_and_never_uses_disk_to_display_matches()
    {
        var directory = Directory.CreateTempSubdirectory("dokploy-fixture-");
        var path = Path.Combine(directory.FullName, "dokploy-hints.json");
        try
        {
            using var provider = new Provider { Extra = 6, CompleteOverview = true, CacheDirectory = directory.FullName };
            var first = provider.Reader();
            Assert.False((await first.InventoryAsync(default)).Complete);
            provider.Time.Advance(60);
            Assert.True((await first.InventoryAsync(default)).Complete);
            using var file = JsonDocument.Parse(await File.ReadAllBytesAsync(path));
            Assert.Equal(10, file.RootElement.GetArrayLength());
            foreach (var row in file.RootElement.EnumerateArray())
            {
                Assert.Equal(4, row.EnumerateObject().Count());
                Assert.Matches("^[A-F0-9]{64}$", row.GetProperty("ServiceHash").GetString());
                Assert.Matches("^[A-F0-9]{64}$", row.GetProperty("SummaryHash").GetString());
                Assert.True(row.GetProperty("ReadAt").TryGetDateTimeOffset(out _));
                Assert.True(row.GetProperty("Matched").ValueKind is JsonValueKind.True or JsonValueKind.False);
            }

            var before = provider.Count("");
            var restarted = await provider.Reader().InventoryAsync(default);
            Assert.True(restarted.Complete);
            Assert.Equal(2, restarted.Services.Length);
            Assert.Equal(5, provider.Count("") - before); // Overview, two searches and both positive details.
            provider.Fail = "compose.one";
            var unavailable = await provider.Reader().InventoryAsync(default);
            Assert.False(unavailable.Complete);
            Assert.StartsWith("application-", Assert.Single(unavailable.Services).Key);
            provider.Fail = null;
            provider.ExtraRevision++;
            Assert.False((await provider.Reader().InventoryAsync(default)).Complete);
            provider.Time.Advance(46 * 60);
            Assert.False((await provider.Reader().InventoryAsync(default)).Complete);
            await File.WriteAllTextAsync(path, "{");
            Assert.False((await provider.Reader().InventoryAsync(default)).Complete);
        }
        finally
        {
            File.Delete(path);
            directory.Delete();
        }
    }

    [Fact]
    public async Task Error_hints_only_use_known_patterns_from_the_dedicated_failure_field()
    {
        using var provider = new Provider
        {
            Errors = ["No space left on device", "Bind: address already in use", "repository not found",
                "pull access denied", "failed to read dockerfile", "compose file not found", "health check failed",
                "context deadline exceeded", "failed to solve", "Some unknown error", null]
        };
        var client = provider.Reader();
        var service = (await client.InventoryAsync(default)).Services.First();
        var events = await client.HistoryAsync(service, default);
        Assert.Equal(11, events.Length);
        string[] labels = ["diskplads", "port", "GitHub", "hente containerimaget", "Dockerfile", "Compose-filen",
            "sundhedstjek", "Tidsgrænsen", "bygge containerimaget", "ingen genkendelig årsag", "ingen genkendelig årsag"];
        for (int i = 0; i < labels.Length; i++)
            Assert.Contains(labels[i], events[i].Error);
        Assert.DoesNotContain("private-marker", JsonSerializer.Serialize(events));
        Assert.Equal(events.First(), service.Latest);
    }

    [Fact]
    public async Task Missing_credentials_or_unsafe_base_address_do_not_send_requests()
    {
        using var provider = new Provider();
        foreach (var client in new[] { provider.Reader(key: ""), provider.Reader("http://example.org"),
                     provider.Reader("https://private-marker@example.org") })
        {
            var result = await client.InventoryAsync(default);
            Assert.False(result.Complete);
            Assert.Null(result.FetchedAt);
            Assert.Empty(result.Services);
        }
        Assert.Equal(0, provider.Count(""));
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset now = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(int seconds) => now = now.AddSeconds(seconds);
    }

    // Same response shapes as Dokploy search, detail, overview and deployment endpoints,
    // with wholly fictitious IDs, hosts, dates and private values.
    private sealed class Provider : HttpMessageHandler, IHttpClientFactory
    {
        private readonly ConcurrentQueue<string> calls = new();
        public Clock Time { get; } = new();
        public string? Fail { get; set; }
        public int Extra { get; set; }
        public int ExtraMatches { get; init; }
        public bool LimitOverview { get; set; }
        public int LimitAfter { get; set; } = int.MaxValue;
        public bool CompleteOverview { get; init; }
        public bool Paged { get; init; }
        public string? CacheDirectory { get; init; }
        public int ExtraRevision { get; set; }
        public int Revision { get; set; }
        public bool RateLimited { get; set; }
        public bool Running { get; init; }
        public string?[]? Errors { get; init; }
        public DeploymentEvent[]? Timeline { get; init; }
        public string GitUrl { get; init; } = "https://github.com/mercantec-ghc/school-repo.git";
        public int Count(string prefix) => calls.Count(x => x.StartsWith(prefix, StringComparison.Ordinal));
        public bool Requested(string path) => calls.Contains(path);

        public DokployReader Reader(string address = "https://dokploy.example.org", string key = "test-key") =>
            new(this, new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Olc:DokployUrl"] = address, ["Olc:DokployApiKey"] = key,
                ["DeploymentMonitoring:CacheDirectory"] = CacheDirectory
            }).Build(), Time);

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("test-key", Assert.Single(request.Headers.GetValues("x-api-key")));
            var uri = request.RequestUri!;
            Assert.Equal("dokploy.example.org", uri.Host);
            Assert.StartsWith("/api/", uri.AbsolutePath);
            var path = uri.PathAndQuery[5..];
            calls.Enqueue(path);
            bool overLimit = calls.Count > LimitAfter;
            await Task.Yield();
            if (LimitOverview && path == "overview.services")
                return new(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new(TimeSpan.FromSeconds(59)) } };
            if (RateLimited || overLimit)
                return new(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new(TimeSpan.FromSeconds(90)) } };
            if (Fail != null && path.StartsWith(Fail, StringComparison.Ordinal))
                return new(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("private-marker") };

            var kind = path.StartsWith("application") || path.StartsWith("deployment.all?") ? "application" : "compose";
            var field = kind + "Id";
            var extra = kind == "application" ? Extra : 0;
            object body;
            if (path == "overview.services")
                body = Overview();
            else if (path.StartsWith(kind + ".search?limit=100&offset="))
            {
                var offset = int.Parse(path.Split('=')[^1]);
                var raw = Enumerable.Range(0, Paged ? 100 : 0).Select(i =>
                    new Dictionary<string, object> { [field] = i.ToString(), ["sourceType"] = "raw" });
                var candidates = new[] { "private-marker", "unrelated" }
                    .Concat(Enumerable.Range(0, extra).Select(i => "extra-" + i)).Select(id =>
                    new Dictionary<string, object> { [field] = id, ["sourceType"] = kind == "compose" ? "git" : "github" });
                body = new { total = (Paged ? 102 : 2) + extra, items = raw.Concat(candidates).Skip(offset).Take(100) };
            }
            else if (path.StartsWith("application.one?applicationId=extra-") &&
                (Running || int.Parse(path.Split('-')[^1]) < ExtraMatches))
            {
                var id = path.Split('=')[1];
                body = new { applicationId = id, sourceType = "github", owner = "Mercantec-GHC", repository = "another",
                    domains = Array.Empty<object>(), deployments = new[] { new
                    {
                        applicationId = id, deploymentId = "deployment-" + id, status = Running ? "running" : "done"
                    } } };
            }
            else if (path == $"{kind}.one?{field}=unrelated" || path.StartsWith("application.one?applicationId=extra-"))
                body = new Dictionary<string, object> { [field] = path.Split('=')[1], ["sourceType"] = "github",
                    ["owner"] = "other", ["repository"] = "school-repo" };
            else if (path == $"{kind}.one?{field}=private-marker")
                body = new Dictionary<string, object>
                {
                    [field] = "private-marker", ["name"] = "Web", ["sourceType"] = kind == "compose" ? "git" : "github",
                    ["owner"] = "MERCANTEC-GHC", ["repository"] = "school-repo", ["branch"] = "main",
                    ["customGitUrl"] = GitUrl, ["customGitBranch"] = "main",
                    ["env"] = "private-marker", ["environment"] = "private-marker", ["appName"] = "private-marker",
                    ["deployments"] = Events(field), ["domains"] = new object[]
                    {
                        new { host = "example.org", path = "/", enabled = true, https = false },
                        new { host = "EXAMPLE.org", path = "/", enabled = true },
                        new { host = "example.org", path = "/demo", enabled = true },
                        new { host = "example.org", path = "/?token=private-marker", enabled = true },
                        new { host = "disabled.example.org", enabled = false },
                        new { host = "127.0.0.1", enabled = true },
                        new { host = "api.internal", enabled = true },
                        new { host = "private-marker@example.org", enabled = true }
                    }
                };
            else if (path is "deployment.all?applicationId=private-marker" or "deployment.allByCompose?composeId=private-marker")
                body = new { success = true, data = Events(field) };
            else throw new Xunit.Sdk.XunitException("Uventet Dokploy-kald");
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
        }

        private IEnumerable<object> Overview()
        {
            foreach (var type in new[] { "application", "compose" })
            {
                yield return new { id = "private-marker", type, environmentName = "production",
                    projectId = "private-marker", lastDeployAt = DateTimeOffset.UnixEpoch.AddDays(Revision) };
                if (!CompleteOverview) continue;
                yield return new { id = "unrelated", type };
                if (Paged) for (int i = 0; i < 100; i++) yield return new { id = i.ToString(), type };
                if (type == "application")
                    for (int i = 0; i < Extra; i++) yield return new { id = "extra-" + i, type, status = "status" + ExtraRevision };
            }
        }

        private IEnumerable<object> Events(string field)
        {
            if (Timeline is not null)
            {
                for (int i = 0; i < Timeline.Length; i++)
                {
                    var e = Timeline[i];
                    yield return new Dictionary<string, object?>
                    {
                        [field] = "private-marker", ["deploymentId"] = "private-marker-" + i, ["status"] = e.Status,
                        ["createdAt"] = e.CreatedAt, ["startedAt"] = e.StartedAt, ["finishedAt"] = e.FinishedAt,
                        ["title"] = "private-marker", ["errorMessage"] = "private-marker"
                    };
                }
                yield break;
            }
            if (Errors is not null)
            {
                for (var index = 0; index < Errors.Length; index++)
                    yield return new Dictionary<string, object?>
                    {
                        [field] = "private-marker", ["deploymentId"] = "private-marker-" + index, ["status"] = "failed",
                        ["createdAt"] = DateTimeOffset.UnixEpoch.AddDays(-index),
                        ["title"] = "disk quota exceeded", ["description"] = "failed to solve",
                        ["errorMessage"] = Errors[index] is { } text ? "private-marker " + text : null
                    };
                yield break;
            }
            foreach (int i in Enumerable.Range(0, 14).Append(1))
            {
                var start = DateTimeOffset.UnixEpoch.AddMinutes(i);
                yield return new Dictionary<string, object>
                {
                    [field] = i == 12 ? "another" : "private-marker", ["deploymentId"] = "private-marker-" + i,
                    ["isPreviewDeployment"] = i == 13, ["status"] = Running ? "running" : i == 11 ? "error" : "done",
                    ["createdAt"] = start.AddSeconds(-1), ["startedAt"] = start, ["finishedAt"] = start.AddSeconds(5),
                    ["title"] = "private-marker", ["description"] = "private-marker", ["errorMessage"] = "private-marker",
                    ["logPath"] = "private-marker"
                };
            }
        }
    }
}
