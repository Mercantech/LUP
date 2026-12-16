using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Microsoft.Extensions.Logging;

namespace Mercantec.Tech.Api.Deployments;

public sealed record DokployInventory(DokployService[] Services, bool Complete, DateTimeOffset? FetchedAt);

public sealed record DokployService(string Key, string Name, string Repository, string? Branch,
    string? Environment, string[] Urls, DeploymentEvent? Latest,
    DeploymentEvent[]? Recent = null, DeploymentEvent? LastSuccess = null);

public interface IDokployReader
{
    Task<DokployInventory> InventoryAsync(CancellationToken ct);
    Task<DeploymentEvent[]> HistoryAsync(DokployService service, CancellationToken ct);
}

// Shared across requests. Keep provider IDs on the server and cache only the projected fields.
public sealed class DokployReader(IHttpClientFactory clients, IConfiguration config, TimeProvider clock,
    ILogger<DokployReader>? log = null) : IDokployReader
{
    public const string ClientName = "project-deployments";
    private const int PageSize = 100;
    // Keep headroom for service history, OLC and other readers of the same upstream API key.
    private const int MaximumCalls = 8;
    private readonly DokployRestartCache restart = new(config["DeploymentMonitoring:CacheDirectory"], log);
    private readonly SemaphoreSlim refresh = new(1, 1);
    private readonly SemaphoreSlim connections = new(3, 3);
    private Dictionary<string, Entry> entries = [];
    private readonly Dictionary<string, DateTimeOffset> failedAt = [];
    private DokployInventory inventory = new([], false, null);
    private DateTimeOffset refreshAt;
    private long blockedUntil;
    private ServiceIndex? index;
    private int callBudget = MaximumCalls;
    private int throttledRounds, healthyRounds;

    private sealed record ServiceIndex(Source[] Sources, HashSet<(string Kind, string Id)> Ids, DateTimeOffset Expires);

    private sealed record Source(string Kind, string Id)
    {
        public string Fingerprint { get; } = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Kind + ":" + Id)));
        public string Key => Kind + "-" + Fingerprint;
        public string Query => Kind + "Id=" + Uri.EscapeDataString(Id);
        public string HistoryPath => (Kind == "application" ? "deployment.all?" : "deployment.allByCompose?") + Query;
    }

    private sealed record Entry(Source Source, DokployService? View, DateTimeOffset ReadAt, DokployPayload.Summary? Summary)
    {
        public readonly SemaphoreSlim HistoryGate = new(1, 1);
        public DeploymentEvent[]? History;
        public DateTimeOffset RetryHistoryAt;
    }

    public async Task<DokployInventory> InventoryAsync(CancellationToken ct)
    {
        await refresh.WaitAsync(ct);
        try
        {
            var now = clock.GetUtcNow();
            var wait = TimeSpan.FromTicks(Interlocked.Read(ref blockedUntil) - now.UtcTicks);
            if (wait > TimeSpan.Zero && wait <= TimeSpan.FromSeconds(3))
            {
                // A minute worker can arrive just before a Retry-After window ends.
                await Task.Delay(wait, clock, ct);
                now = clock.GetUtcNow();
            }
            if (now.UtcTicks < Interlocked.Read(ref blockedUntil)) return inventory with { Complete = false };
            if (now < refreshAt) return inventory;
            // Page loads and the minute worker share a single request budget, even on cancellation.
            refreshAt = now.AddMinutes(1);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(25));
            await RefreshAsync(ct, timeout.Token);
            return inventory;
        }
        finally { refresh.Release(); }
    }

    private async Task<(Source[] Found, bool Complete, int Calls)> SourcesAsync(
        Dictionary<(string Kind, string Id), DokployPayload.Summary> summaries, Dictionary<string, Entry> next,
        DateTimeOffset now, CancellationToken timeout)
    {
        // The small overview is fetched every time. Only reuse the paginated index if both
        // sources agreed on every service ID and the full set is still unchanged.
        if (index is not null && now < index.Expires && index.Ids.SetEquals(summaries.Keys))
            return (index.Sources, true, 0);

        bool complete = true;
        int calls = 0;
        var all = new HashSet<(string Kind, string Id)>();
        var found = new List<Source>();
        foreach (var kind in new[] { "application", "compose" })
        {
            int offset = 0;
            try
            {
                // Compose search does not search by GitHub owner. Both kinds can use a custom Git URL.
                while (true)
                {
                    calls++;
                    var page = await ReadAsync($"{kind}.search?limit={PageSize}&offset={offset}",
                        json => DokployPayload.Search(json, kind), timeout);
                    foreach (var item in page.Items)
                    {
                        if (!all.Add((kind, item.Id))) throw new HttpRequestException();
                        if (item.Candidate) found.Add(new Source(kind, item.Id));
                    }
                    offset += page.Items.Length;
                    if (offset == page.Total) break;
                    if (page.Items.Length == 0 || offset > page.Total) throw new HttpRequestException();
                }
                // A shrinking or empty search result must not trigger pauses for sources still in the overview.
                if (summaries.Keys.Any(s => s.Kind == kind && !all.Contains(s))) throw new HttpRequestException();
            }
            catch (HttpRequestException)
            {
                complete = false;
                foreach (var (key, entry) in entries)
                    if (entry.Source.Kind == kind && now - entry.ReadAt < TimeSpan.FromMinutes(10)) next[key] = entry;
            }
        }
        var result = found.ToArray();
        if (complete && all.SetEquals(summaries.Keys))
            index = new(result, all, now.AddHours(1));
        return (result, complete, calls);
    }

    private async Task RefreshAsync(CancellationToken caller, CancellationToken timeout)
    {
        var now = clock.GetUtcNow();
        Dictionary<(string Kind, string Id), DokployPayload.Summary> summaries;
        try { summaries = await ReadAsync("overview.services", DokployPayload.Overview, timeout); }
        catch (HttpRequestException)
        {
            caller.ThrowIfCancellationRequested();
            // A failed overview is not an empty service list. Keep the last confirmed index,
            // the partially populated entries and the timestamp of the last usable response.
            inventory = inventory with { Complete = false };
            var limited = now.UtcTicks < Interlocked.Read(ref blockedUntil);
            AdjustBudget(limited, 1, 0);
            log?.LogInformation("Dokploy-oversigten kunne ikke hentes. Beholder {Count} tjenester. Pause {Paused}.",
                inventory.Services.Length, limited);
            return;
        }

        var next = new Dictionary<string, Entry>();
        var scan = await SourcesAsync(summaries, next, now, timeout);
        bool complete = scan.Complete;
        var indexCalls = 1 + scan.Calls;
        var capacity = Math.Max(1, callBudget - indexCalls);
        await restart.LoadAsync(now, caller);

        // The two search indexes lack repository names. Fill the cache in bounded batches, then
        // prioritize changed deployments and rotate through unchanged configurations more slowly.
        var candidates = new List<(Source Source, DokployPayload.Summary? Summary, bool Required,
            bool Priority, DateTimeOffset FailedAt, TimeSpan Age)>();
        foreach (var source in scan.Found)
        {
            entries.TryGetValue(source.Key, out var previous);
            summaries.TryGetValue((source.Kind, source.Id), out var summary);
            bool priority = previous?.View is not null && previous.Summary != summary;
            if (previous is null && summary is not null && restart.Find(source.Fingerprint, now) is { } hint)
            {
                if (hint.Matched) priority = true;
                else if (hint.SummaryHash == DokployRestartCache.Hash(summary))
                    previous = new Entry(source, null, hint.ReadAt, summary);
            }
            summary ??= previous?.Summary;
            var age = previous is null ? TimeSpan.MaxValue : now - previous.ReadAt;
            if (previous is not null && age < TimeSpan.FromHours(1)) next[source.Key] = previous;
            var failure = failedAt.GetValueOrDefault(source.Key);
            bool required = previous is null || previous.Summary != summary || age >= TimeSpan.FromHours(1)
                || failure != default;
            // Running deployments need frequent polling, but the service is already accounted for.
            if (required || previous?.View?.Latest?.Status is "running" or "queued" ||
                age >= TimeSpan.FromMinutes(previous?.View is null ? 45 : 5))
                candidates.Add((source, summary, required, priority, failure, age));
        }
        // A broken endpoint must not take the same slot forever while other sources remain unknown.
        // Project membership only affects lookup order. Every match still requires a verified GitHub source.
        var projects = entries.Values.Where(x => x.View is not null).Select(x => x.Summary?.ProjectId)
            .OfType<string>().ToHashSet();
        var batch = candidates.OrderByDescending(x => x.Required).ThenBy(x => x.FailedAt)
            .ThenByDescending(x => x.Priority).ThenByDescending(x => x.Age)
            .ThenByDescending(x => x.Summary?.ProjectId is { } id && projects.Contains(id))
            .Take(capacity);
        var pending = Math.Max(0, candidates.Count(x => x.Required) - capacity);
        if (pending > 0) complete = false;
        var results = await Task.WhenAll(batch.Select(async item =>
        {
            var source = item.Source;
            try
            {
                var view = await ReadAsync($"{source.Kind}.one?{source.Query}",
                    json => DokployPayload.Service(json, source.Kind, source.Id, source.Key, item.Summary?.Environment), timeout);
                return (source.Key, Entry: new Entry(source, view, now, item.Summary));
            }
            catch (HttpRequestException) { return (source.Key, Entry: (Entry?)null); }
        }));
        caller.ThrowIfCancellationRequested();
        var throttled = now.UtcTicks < Interlocked.Read(ref blockedUntil);
        var succeeded = results.Count(x => x.Entry != null);
        AdjustBudget(throttled, indexCalls, succeeded);
        foreach (var result in results)
        {
            if (result.Entry is null)
            {
                complete = false;
                if (!throttled) failedAt[result.Key] = now;
            }
            else
            {
                next[result.Key] = result.Entry;
                failedAt.Remove(result.Key);
                var entry = result.Entry;
                if (entry.Summary != null)
                    restart.Remember(entry.Source.Fingerprint, entry.Summary, entry.ReadAt, entry.View != null);
            }
        }
        if (complete) failedAt.Clear();
        entries = next;
        var services = next.Values.Select(entry => entry.View).OfType<DokployService>()
            .OrderBy(x => x.Repository, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Key, StringComparer.Ordinal).ToArray();
        if (complete && (!inventory.Complete || services.Length != inventory.Services.Length))
            log?.LogInformation("Dokploy har gennemgået {Count} kandidater og fundet {Services} tjenester for {Repos} Mercantec-GHC-repos.",
                scan.Found.Length, services.Length, services.Select(s => s.Repository).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        inventory = new(services, complete, complete || succeeded > 0 ? now : inventory.FetchedAt);
        if (scan.Complete && succeeded > 0)
            await restart.SaveAsync(scan.Found.Select(x => x.Fingerprint), now, caller);
        if (!complete)
            log?.LogInformation("Dokploy har {Count} kandidater, {Matched} match, {Pending} afventende opslag, " +
                "{Failed} fejlede opslag, pause {Paused} og budget {Budget}.", scan.Found.Length, services.Length, pending,
                results.Length - succeeded, throttled, callBudget);
    }

    private void AdjustBudget(bool throttled, int indexCalls, int succeeded)
    {
        if (throttled)
        {
            healthyRounds = 0;
            // Use the observed number of successful requests. An isolated 429 before even the
            // first detail request may be from another client, so wait for repetition in that case.
            if (++throttledRounds >= 2 || succeeded > 0)
                callBudget = Math.Max(4, Math.Min(callBudget - 1, indexCalls + succeeded));
        }
        else
        {
            throttledRounds = 0;
            if (++healthyRounds < 15) return;
            healthyRounds = 0;
            callBudget = Math.Min(MaximumCalls, callBudget + 1);
        }
    }

    public async Task<DeploymentEvent[]> HistoryAsync(DokployService service, CancellationToken ct)
    {
        Entry entry;
        await refresh.WaitAsync(ct);
        try
        {
            if (!entries.TryGetValue(service.Key, out var current) || current.View?.Repository != service.Repository ||
                clock.GetUtcNow() - current.ReadAt >= TimeSpan.FromHours(1))
                throw new HttpRequestException("Tjenesten er ikke i den aktuelle oversigt.");
            entry = current;
        }
        finally { refresh.Release(); }

        await entry.HistoryGate.WaitAsync(ct);
        try
        {
            if (clock.GetUtcNow() >= entry.RetryHistoryAt)
            {
                try
                {
                    entry.History = await ReadAsync(entry.Source.HistoryPath,
                        json => DokployPayload.History(json, entry.Source.Kind, entry.Source.Id), ct);
                }
                catch (HttpRequestException) { entry.History = null; }
                ct.ThrowIfCancellationRequested();
                entry.RetryHistoryAt = clock.GetUtcNow().AddSeconds(15);
            }
            return entry.History ?? throw new HttpRequestException("Historikken kunne ikke hentes fra Dokploy.");
        }
        finally { entry.HistoryGate.Release(); }
    }

    private async Task<T> ReadAsync<T>(string path, Func<JsonElement, T> project, CancellationToken ct)
    {
        var key = config["Olc:DokployApiKey"];
        if (string.IsNullOrWhiteSpace(key) ||
            !Uri.TryCreate(config["Olc:DokployUrl"], UriKind.Absolute, out var source) ||
            (source.Scheme != Uri.UriSchemeHttps && !(source.Scheme == Uri.UriSchemeHttp && source.IsLoopback)) ||
            source.UserInfo.Length != 0 || source.Query.Length != 0 || source.Fragment.Length != 0)
            throw new HttpRequestException("Dokploy er ikke konfigureret.");

        try
        {
            await connections.WaitAsync(ct);
            try
            {
                if (clock.GetUtcNow().UtcTicks < Interlocked.Read(ref blockedUntil)) throw new HttpRequestException();
                if (path.Contains(".one?", StringComparison.Ordinal))
                    await Task.Delay(Random.Shared.Next(70, 220), ct);
                if (clock.GetUtcNow().UtcTicks < Interlocked.Read(ref blockedUntil)) throw new HttpRequestException();
                using var http = clients.CreateClient(ClientName);
                using var request = new HttpRequestMessage(HttpMethod.Get, source.AbsoluteUri.TrimEnd('/') + "/api/" + path);
                request.Headers.Add("x-api-key", key);
                using var response = await http.SendAsync(request, ct);
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    var now = clock.GetUtcNow();
                    var retry = response.Headers.RetryAfter;
                    var wait = retry?.Delta ?? retry?.Date - now ?? TimeSpan.FromSeconds(60);
                    Interlocked.Exchange(ref blockedUntil, now.AddSeconds(Math.Clamp(wait.TotalSeconds, 15, 600)).UtcTicks);
                }
                response.EnsureSuccessStatusCode();
                using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
                var root = document.RootElement;
                if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("success", out var success)
                    && success.ValueKind == JsonValueKind.False) throw new JsonException();
                if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out var data)) root = data;
                return project(root);
            }
            finally { connections.Release(); }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException
            or IOException or FormatException or InvalidOperationException)
        {
            // The upstream error, response body and request URI can contain sensitive data.
            throw new HttpRequestException("Dokploy kunne ikke levere data.");
        }
    }
}
