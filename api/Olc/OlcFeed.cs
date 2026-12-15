using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Olc;

public interface IOlcFeed
{
    Task<OlcDashboard> ReadAsync(CancellationToken ct);
}

// One refresh per source across screens. Separate scopes keep parallel EF reads independent.
public sealed class OlcFeed(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OlcFeed> log) : IOlcFeed
{
    private readonly OlcCache<OlcDay> schedule = new();
    private readonly OlcCache<OlcTeacher> kasper = new(), mathias = new();
    private readonly OlcCache<OlcDeployment[]> deployments = new();

    public async Task<OlcDashboard> ReadAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var day = Read(schedule, "hold", (sp, token) => sp.GetRequiredService<OlcSchedule>().ReadAsync(now, token), ct);
        var k = Read(kasper, "kasper", (sp, token) => sp.GetRequiredService<OlcTeachers>().ReadAsync("kasper", now, token), ct);
        var m = Read(mathias, "mathias", (sp, token) => sp.GetRequiredService<OlcTeachers>().ReadAsync("mathias", now, token), ct);
        var d = Read(deployments, "dokploy", (sp, token) => sp.GetRequiredService<OlcDeployments>().ReadAsync(token), ct);
        await Task.WhenAll(day, k, m, d);
        return new(clock.GetUtcNow(), await day, await k, await m, await d);
    }

    private Task<OlcSource<T>> Read<T>(OlcCache<T> cache, string source,
        Func<IServiceProvider, CancellationToken, Task<T>> fetch, CancellationToken ct) where T : class =>
        cache.ReadAsync(clock, async token =>
        {
            await using var scope = scopes.CreateAsyncScope();
            return await fetch(scope.ServiceProvider, token);
        }, error => log.LogWarning("OLC {Source} unavailable ({Error})", source, error.GetType().Name), ct);
}

internal sealed class OlcCache<T> where T : class
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private OlcSource<T> last = new(null, null, true);
    private DateTimeOffset retryAt;

    public async Task<OlcSource<T>> ReadAsync(TimeProvider clock, Func<CancellationToken, Task<T>> fetch,
        Action<Exception> report, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var now = clock.GetUtcNow();
            if (now >= retryAt)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                try
                {
                    var data = await fetch(timeout.Token);
                    last = new(data, clock.GetUtcNow(), false);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    report(ex);
                    last = last with { Stale = true };
                }
                retryAt = now.AddSeconds(25);
            }
            if (last.Data is not null && last.Expired(clock.GetUtcNow()))
                last = new(null, last.UpdatedAt, true);
            return last;
        }
        finally { gate.Release(); }
    }
}
