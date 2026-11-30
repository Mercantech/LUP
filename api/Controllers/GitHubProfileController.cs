using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/me/github")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class GitHubProfileController(AppDbContext db, GitHubProfileSources sources) : ControllerBase
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromHours(24);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMinutes(5);

    [HttpGet]
    public async Task<ActionResult<GitHubProfileState>> Get(CancellationToken ct)
    {
        if (CheckSubject(false, out var subject) is { } failure)
            return failure;
        return Ok(await ReadStateAsync(subject, ct));
    }

    [HttpPost("sync")]
    [EnableRateLimiting("github-profile-sync")]
    public async Task<ActionResult<GitHubProfileState>> Sync(CancellationToken ct, [FromQuery] bool refresh = false)
    {
        if (CheckSubject(true, out var subject) is { } failure)
            return failure;
        if (!AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var bearer) ||
            !string.Equals(bearer.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(bearer.Parameter))
            return Unauthorized();

        (List<long> Accounts, DateTimeOffset At) batch;
        try
        {
            batch = await ReconcileAccountsAsync(subject, bearer, refresh, ct);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            return Unauthorized();
        }
        catch (Exception ex) when (IsUpstreamFailure(ex, ct))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        // GitHub outages must never undo an Auth link or unlink. Bound the enrichment time for the entire set.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(8));
        foreach (var id in batch.Accounts)
        {
            if (deadline.IsCancellationRequested)
                break;
            string? json;
            try
            {
                json = await sources.GetPublicProfileAsync(id, deadline.Token);
            }
            catch (Exception ex) when (IsUpstreamFailure(ex, ct))
            {
                continue;
            }
            if (json is not null)
            {
                // A newer request or an unlink may have replaced this reservation during the network call.
                await db.GitHubAccountProfiles.Where(x => x.UserSub == subject && x.GitHubId == id && x.LastProfileAttemptAtUtc == batch.At)
                    .ExecuteUpdateAsync(update => update.SetProperty(x => x.PublicProfileJson, json)
                        .SetProperty(x => x.ProfileUpdatedAtUtc, batch.At), ct);
            }
        }
        return Ok(await ReadStateAsync(subject, ct));
    }

    private async Task<(List<long>, DateTimeOffset)> ReconcileAccountsAsync(
        Guid subject, AuthenticationHeaderValue bearer, bool refresh, CancellationToken ct)
    {
        var knownIds = new HashSet<long>();
        for (var pass = 0; pass < 3; pass++)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            if (db.Database.IsNpgsql())
            {
                // The two-argument lock identifies the owner; single-argument locks identify GitHub IDs.
                // Every owner takes account locks in the same order, including IDs currently held by another owner.
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(609138, hashtext({subject.ToString()}))", ct);
                knownIds.UnionWith(await db.GitHubAccountProfiles.Where(p => p.UserSub == subject).Select(p => p.GitHubId).ToListAsync(ct));
                foreach (var id in knownIds.Order())
                    await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({id})", ct);
            }

            var links = await sources.GetLinkedAccountsAsync(subject, bearer, ct);
            if (db.Database.IsNpgsql() && !knownIds.IsSupersetOf(links.Keys))
            {
                // A newly discovered ID can be moving between accounts. Re-read Auth while holding its lock.
                knownIds.UnionWith(links.Keys);
                continue;
            }

            var ids = links.Keys.ToArray();
            await db.GitHubAccountProfiles.Where(x => x.UserSub != subject && ids.Contains(x.GitHubId)).ExecuteDeleteAsync(ct);
            var profiles = await db.GitHubAccountProfiles.Where(x => x.UserSub == subject).ToDictionaryAsync(x => x.GitHubId, ct);
            db.GitHubAccountProfiles.RemoveRange(profiles.Values.Where(x => !links.ContainsKey(x.GitHubId)));
            var attempt = DateTimeOffset.UtcNow;
            var pending = new List<long>();
            foreach (var (id, link) in links)
            {
                if (!profiles.TryGetValue(id, out var profile))
                {
                    profile = new GitHubAccountProfile { UserSub = subject, GitHubId = id };
                    db.GitHubAccountProfiles.Add(profile);
                }
                var linkChanged = profile.LinkedAtUtc != link.LinkedAtUtc || profile.AuthLogin != link.Login;
                profile.AuthLogin = link.Login;
                profile.AuthEmail = link.Email;
                profile.LinkedAtUtc = link.LinkedAtUtc.ToUniversalTime();
                profile.LastUsedAtUtc = link.LastUsedAtUtc?.ToUniversalTime();
                var stale = profile.ProfileUpdatedAtUtc is null || profile.ProfileUpdatedAtUtc <= attempt - RefreshInterval ||
                            profile.LastProfileAttemptAtUtc > profile.ProfileUpdatedAtUtc;
                var canRetry = profile.LastProfileAttemptAtUtc is null || profile.LastProfileAttemptAtUtc <= attempt - RetryInterval;
                if (linkChanged || (canRetry && (refresh || stale)))
                {
                    profile.LastProfileAttemptAtUtc = attempt;
                    pending.Add(id);
                }
            }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return (pending, attempt);
        }
        throw new HttpRequestException("Linked accounts changed during synchronization.");
    }

    private async Task<GitHubProfileState> ReadStateAsync(Guid subject, CancellationToken ct)
    {
        var profiles = await db.GitHubAccountProfiles.AsNoTracking().Where(x => x.UserSub == subject)
            .OrderBy(x => x.GitHubId).ToListAsync(ct);
        var accounts = profiles.Select(profile =>
        {
            using var data = profile.PublicProfileJson is { } json ? JsonDocument.Parse(json) : null;
            var login = data?.RootElement.GetProperty("login").GetString() ?? profile.AuthLogin;
            var name = data is not null && data.RootElement.TryGetProperty("name", out var value) ? value.GetString() : null;
            return new GitHubAccountSummary(profile.GitHubId, login, name, profile.LinkedAtUtc, profile.ProfileUpdatedAtUtc);
        }).ToArray();
        return new GitHubProfileState(accounts, profiles.Any(p => p.ProfileUpdatedAtUtc is null || p.LastProfileAttemptAtUtc > p.ProfileUpdatedAtUtc));
    }

    private ActionResult? CheckSubject(bool requireHeader, out Guid subject)
    {
        subject = UserClaims.GetSub(User) ?? Guid.Empty;
        if (User.Identity?.IsAuthenticated != true || subject == Guid.Empty)
            return Unauthorized();
        if (!Request.Headers.TryGetValue(ProfileNameRules.SubjectHeader, out var expected))
            return requireHeader ? Conflict() : null;
        return Guid.TryParse(expected, out var id) && id == subject ? null : Conflict();
    }

    private static bool IsUpstreamFailure(Exception ex, CancellationToken request) =>
        ex is HttpRequestException or JsonException ||
        (ex is OperationCanceledException && !request.IsCancellationRequested);
}
