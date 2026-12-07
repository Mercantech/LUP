using System.Security.Cryptography;
using Mercantec.Tech.Api.Arcade;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/arcade/snake")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ArcadeSnakeController(AppDbContext db, TimeProvider clock) : ControllerBase
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(2);
    private static readonly TimeSpan TimingTolerance = TimeSpan.FromSeconds(2);

    [HttpGet("leaderboard")]
    public async Task<IActionResult> Leaderboard(CancellationToken ct)
    {
        if (!TrySubject(out var subject)) return Unauthorized();
        if (!ExpectedSubject(subject, required: false)) return Conflict(new { error = "account_changed" });
        var rows = await (
            from run in db.ArcadeSnakeRuns.AsNoTracking()
            join profile in db.ProfileNames.AsNoTracking() on run.PublishedProfileSub equals (Guid?)profile.UserSub
            where run.CompletedAtUtc != null && run.Score != null && run.DurationMs != null && run.Won != null
                && run.RulesVersion == SnakeReplay.RulesVersion
            select new RankedRun(run.Id, run.UserSub, profile.DisplayName, run.Score.GetValueOrDefault(), run.DurationMs.GetValueOrDefault(), run.Won.GetValueOrDefault()))
            .ToArrayAsync(ct);
        var eligible = rows.Where(row => IsRankingName(row.DisplayName)).ToArray();
        var points = eligible.OrderByDescending(row => row.Score).ThenByDescending(row => row.Won)
            .ThenBy(row => row.DurationMs).ThenBy(row => row.UserSub).ThenBy(row => row.Id).DistinctBy(row => row.UserSub);
        var times = eligible.Where(row => row.Won).OrderBy(row => row.DurationMs)
            .ThenBy(row => row.UserSub).ThenBy(row => row.Id).DistinctBy(row => row.UserSub);
        var rankedPoints = Rank(points, subject, timed: false);
        var rankedTimes = Rank(times, subject, timed: true);
        return Ok(new ArcadeSnakeLeaderboard(rankedPoints.Take(10).ToArray(), rankedTimes.Take(10).ToArray(),
            rankedPoints.SingleOrDefault(entry => entry.IsMe)));
    }

    [HttpPost("runs"), RequestSizeLimit(1024)]
    public async Task<IActionResult> Start(CancellationToken ct)
    {
        if (!TrySubject(out var subject)) return Unauthorized();
        if (!ExpectedSubject(subject, required: true)) return Conflict(new { error = "account_changed" });
        var now = clock.GetUtcNow();
        var pending = await db.ArcadeSnakeRuns.AsNoTracking().Where(run => run.UserSub == subject && run.CompletedAtUtc == null)
            .Select(run => new { run.Id, run.ExpiresAtUtc }).ToArrayAsync(ct);
        var expired = pending.Where(run => run.ExpiresAtUtc <= now).Select(run => run.Id).ToArray();
        if (expired.Length > 0)
            await db.ArcadeSnakeRuns.Where(run => expired.Contains(run.Id) && run.CompletedAtUtc == null).ExecuteDeleteAsync(ct);
        var run = new ArcadeSnakeRun
        {
            Id = Guid.NewGuid(), UserSub = subject,
            Seed = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(sizeof(uint))),
            RulesVersion = SnakeReplay.RulesVersion, CreatedAtUtc = now, ExpiresAtUtc = now + SessionLifetime
        };
        db.ArcadeSnakeRuns.Add(run);
        await db.SaveChangesAsync(ct);
        return Ok(new ArcadeSnakeStart(run.Id, checked((uint)run.Seed), run.RulesVersion, run.ExpiresAtUtc));
    }

    // Finishing publishes the verified result; the Arcade UI announces automatic saving before play.
    [HttpPost("runs/{id:guid}/finish"), RequestSizeLimit(2 * 1024 * 1024)]
    public async Task<IActionResult> Finish(Guid id, ArcadeSnakeFinish request, CancellationToken ct)
    {
        if (!TrySubject(out var subject)) return Unauthorized();
        if (!ExpectedSubject(subject, required: true)) return Conflict(new { error = "account_changed" });
        if (!SnakeReplay.ValidInput(request)) return BadRequest(new { error = "invalid_replay" });
        var run = await db.ArcadeSnakeRuns.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && row.UserSub == subject, ct);
        if (run is null) return NotFound(new { error = "run_not_found" });
        var hash = SnakeReplay.Hash(request);
        if (run.CompletedAtUtc is not null) return Saved(run, hash);
        if (request.RulesVersion != run.RulesVersion || run.RulesVersion != SnakeReplay.RulesVersion)
            return BadRequest(new { error = "rules_version_mismatch" });
        var now = clock.GetUtcNow();
        if (now >= run.ExpiresAtUtc) return StatusCode(StatusCodes.Status410Gone, new { error = "run_expired" });
        var name = await db.ProfileNames.AsNoTracking().Where(profile => profile.UserSub == subject)
            .Select(profile => profile.DisplayName).SingleOrDefaultAsync(ct);
        if (!IsRankingName(name)) return UnprocessableEntity(new { error = "display_name_required" });
        if (run.Seed < uint.MinValue || run.Seed > uint.MaxValue
            || !SnakeReplay.TryReplay((uint)run.Seed, request, out var result) || result is null)
            return BadRequest(new { error = "invalid_replay" });
        if (now - run.CreatedAtUtc + TimingTolerance < TimeSpan.FromMilliseconds(result.DurationMs))
            return UnprocessableEntity(new { error = "replay_too_fast" });

        // The conditional update makes completion single-use across concurrent requests. The profile
        // predicate also prevents a name removed during validation from publishing a result.
        var written = await db.ArcadeSnakeRuns.Where(row => row.Id == id && row.UserSub == subject
                && row.CompletedAtUtc == null
                && db.ProfileNames.Any(profile => profile.UserSub == subject && profile.DisplayName == name))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(row => row.CompletedAtUtc, (DateTimeOffset?)now)
                .SetProperty(row => row.PublishedProfileSub, (Guid?)subject)
                .SetProperty(row => row.Score, (int?)result.Score)
                .SetProperty(row => row.DurationMs, (long?)result.DurationMs)
                .SetProperty(row => row.Won, (bool?)result.Won)
                .SetProperty(row => row.ReplayHash, hash), ct);
        if (written == 1) return Ok(result);
        run = await db.ArcadeSnakeRuns.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && row.UserSub == subject, ct);
        if (run?.CompletedAtUtc is not null) return Saved(run, hash);
        return UnprocessableEntity(new { error = "display_name_required" });
    }

    private IActionResult Saved(ArcadeSnakeRun run, string hash) => run.ReplayHash == hash
        && run.Score is int score && run.DurationMs is long duration && run.Won is bool won
        ? Ok(new ArcadeSnakeResult(score, duration, won))
        : Conflict(new { error = "run_already_finished" });

    private bool TrySubject(out Guid subject)
    {
        subject = UserClaims.GetSub(User) ?? Guid.Empty;
        return User.Identity?.IsAuthenticated == true && subject != Guid.Empty;
    }

    private bool ExpectedSubject(Guid subject, bool required) =>
        Request.Headers.TryGetValue(ProfileNameRules.SubjectHeader, out var header)
            ? Guid.TryParse(header.ToString(), out var expected) && expected == subject : !required;

    private static bool IsRankingName(string? name) => ProfileNameRules.TryNormalize(name, out var normalized)
        && normalized is not null && !normalized.Contains('@');

    private static ArcadeSnakeEntry[] Rank(IEnumerable<RankedRun> rows, Guid subject, bool timed)
    {
        var entries = new List<ArcadeSnakeEntry>(10);
        (int Score, bool Won, long Duration)? previous = null;
        var rank = 0;
        foreach (var row in rows)
        {
            var value = (timed ? 0 : row.Score, timed || row.Won, row.DurationMs);
            if (previous != value) rank = entries.Count + 1;
            previous = value;
            entries.Add(new(rank, row.DisplayName.Trim(), row.Score, row.DurationMs, row.Won, row.UserSub == subject));
        }
        return entries.ToArray();
    }

    private sealed record RankedRun(Guid Id, Guid UserSub, string DisplayName, int Score, long DurationMs, bool Won);
}
