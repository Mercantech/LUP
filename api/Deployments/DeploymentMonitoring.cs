using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Deployments;

public sealed record MonitorReading(string Url, string State, DateTimeOffset? CheckedAt, double? ResponseMs,
    string? Action = null, bool Owned = false);

public sealed record MonitorReport(MonitorReading[] Items, int Paused = 0, string[]? Pauses = null);

public sealed record MonitoringSnapshot(bool Available, IReadOnlyDictionary<string, MonitorReading> Items)
{
    public static readonly MonitoringSnapshot Unavailable = new(false, new Dictionary<string, MonitorReading>());
    public DeploymentAddress For(string url, Guid? manualId = null, int version = 0) =>
        Available && Items.TryGetValue(url, out var item)
            ? new(url, item.State, item.CheckedAt, item.ResponseMs, manualId, version)
            : new(url, Available ? "pending" : "unknown", null, null, manualId, version);
}

// Only the reconciler ever changes monitoring. Page views do not start probes or create checks.
public sealed class DeploymentMonitoring(IHttpClientFactory clients, IConfiguration config,
    TimeProvider clock, ILogger<DeploymentMonitoring> log)
{
    public const string ClientName = "DeploymentMonitoring";
    private sealed record Stored(MonitoringSnapshot Data, DateTimeOffset At);
    private volatile Stored? last;

    public bool Active => string.Equals(config["DeploymentMonitoring:Mode"], "active", StringComparison.OrdinalIgnoreCase);
    public bool Enabled => Active || string.Equals(config["DeploymentMonitoring:Mode"], "preview", StringComparison.OrdinalIgnoreCase);

    public MonitoringSnapshot Snapshot => last is { } stored && clock.GetUtcNow() - stored.At < TimeSpan.FromMinutes(3)
        ? stored.Data : MonitoringSnapshot.Unavailable;

    public void Invalidate() => last = null;

    public async Task ReconcileAsync(DokployInventory inventory, string[] manual, CancellationToken ct)
    {
        if (!Enabled) return;
        var key = config["DeploymentMonitoring:Key"];
        if (string.IsNullOrWhiteSpace(key) || key.Length < 32 ||
            !Uri.TryCreate(config["DeploymentMonitoring:BaseUrl"], UriKind.Absolute, out var root) ||
            !(root.Scheme == "https" || (root.IsLoopback && root.Scheme == "http")) ||
            root.UserInfo.Length != 0 || root.Query.Length != 0 || root.Fragment.Length != 0)
            throw new InvalidOperationException("UptimeDaddy-forbindelsen mangler.");
        var supplied = inventory.Services.Where(s => DeploymentUrls.FullName(s.Repository) != null)
            .SelectMany(s => s.Urls).Concat(manual).ToArray();
        var normalized = supplied.Select(DeploymentUrls.Normalize).ToArray();
        var urls = normalized.OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var complete = inventory.Complete && inventory.FetchedAt is { } at &&
            clock.GetUtcNow() - at < TimeSpan.FromMinutes(4) && normalized.All(u => u != null);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(root, "/api/integrations/lup/sync"))
        {
            Content = JsonContent.Create(new { urls, complete, preview = !Active })
        };
        request.Headers.Add("X-LUP-Key", key);
        using var client = clients.CreateClient(ClientName);
        using var response = await client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        var report = await response.Content.ReadFromJsonAsync<MonitorReport>(ct);
        if (report?.Items == null) throw new JsonException("Ugyldigt svar fra UptimeDaddy.");
        var requested = urls.ToHashSet(StringComparer.Ordinal);
        var readings = new Dictionary<string, MonitorReading>(StringComparer.Ordinal);
        foreach (var item in report.Items)
        {
            if (DeploymentUrls.Normalize(item.Url) is not { } address || !requested.Contains(address)) continue;
            var state = item.State is "online" or "offline" or "pending" or "ambiguous" or "error" or "maintenance"
                ? item.State : "unknown";
            readings[address] = item with { Url = address, State = state };
        }
        foreach (var missing in requested.Except(readings.Keys).ToArray())
            readings[missing] = new(missing, "unknown", null, null);
        last = new(new(true, readings), clock.GetUtcNow());
        log.LogInformation("UptimeDaddy {Mode}: {Count} adresser, fuldt opslag {Complete}, opret {Create}, genbrug {Reuse}, genoptag {Resume}, pauser {Pause}, fejl {Errors}.",
            Active ? "aktiv" : "prøvekørsel", urls.Length, complete,
            report.Items.Count(r => r.Action == "create"), report.Items.Count(r => r.Action == "reuse"),
            report.Items.Count(r => r.Action == "resume"), report.Pauses?.Length ?? report.Paused,
            readings.Values.Count(r => r.State is "error" or "ambiguous"));
    }
}

public sealed class DeploymentWorker(IServiceScopeFactory scopes, IDokployReader dokploy,
    DeploymentMonitoring monitoring, IConfiguration config, ILogger<DeploymentWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!monitoring.Enabled && string.IsNullOrWhiteSpace(config["Olc:DokployApiKey"])) return;
        // Leave headroom for the provider's minute window, including network latency.
        // UptimeDaddy runs its own probes independently of this reconciliation interval.
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(65));
        do
        {
            try
            {
                var inventory = await dokploy.InventoryAsync(stoppingToken);
                if (!monitoring.Enabled) continue;
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                // No competing synchronisation jobs during a rolling update.
                await using var tx = await db.Database.BeginTransactionAsync(stoppingToken);
                var leader = await db.Database.SqlQueryRaw<bool>(
                    "SELECT pg_try_advisory_xact_lock(61531104262) AS \"Value\"").SingleAsync(stoppingToken);
                if (leader)
                {
                    var manual = await db.ProjectDeploymentAddresses.AsNoTracking().Select(a => a.Url).ToArrayAsync(stoppingToken);
                    await monitoring.ReconcileAsync(inventory, manual, stoppingToken);
                }
                await tx.CommitAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                monitoring.Invalidate();
                log.LogWarning("UptimeDaddy kunne ikke opdateres ({Reason}). Forsøger igen ved næste kontrol.", ex.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
