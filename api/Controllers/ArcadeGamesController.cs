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

[ApiController, Authorize, Route("api/arcade/{game:regex(^(stack|breaker|cake)$)}")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ArcadeGamesController(AppDbContext db, TimeProvider clock) : ControllerBase
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(2);
    private static readonly TimeSpan TimingTolerance = TimeSpan.FromSeconds(2);

    [HttpGet("leaderboard")]
    public async Task<IActionResult> Leaderboard(string game, CancellationToken ct)
    {
        if (!TrySubject(out var subject)) return Unauthorized();
        if (!ExpectedSubject(subject, required: false)) return Conflict(new { error = "account_changed" });
        var version = ArcadeGameReplay.Version(game);
        if (version is null) return NotFound();
        var rows = await (
            from run in db.ArcadeGameRuns.AsNoTracking()
            join profile in db.ProfileNames.AsNoTracking() on run.PublishedProfileSub equals (Guid?)profile.UserSub
            where run.Game == game && run.RulesVersion == version && run.CompletedAtUtc != null
                && run.Score != null && run.DurationMs != null && run.Level != null
            select new RankedRun(run.Id, run.UserSub, profile.DisplayName, run.Score.GetValueOrDefault(),
                run.DurationMs.GetValueOrDefault(), run.Level.GetValueOrDefault()))
            .ToArrayAsync(ct);
        var best = rows.Where(row => IsRankingName(row.DisplayName)).OrderByDescending(row => row.Score)
            .ThenBy(row => row.DurationMs).ThenBy(row => row.UserSub).ThenBy(row => row.Id).DistinctBy(row => row.UserSub);
        var entries = new List<ArcadeGameEntry>(10);
        (int Score, long Duration)? previous = null;
        var rank = 0;
        var position = 0;
        ArcadeGameEntry? me = null;
        foreach (var row in best)
        {
            var value = (row.Score, row.DurationMs);
            if (previous != value) rank = position + 1;
            position++;
            previous = value;
            var entry = new ArcadeGameEntry(rank, row.DisplayName.Trim(), row.Score, row.DurationMs, row.Level, row.UserSub == subject);
            if (entries.Count < 10) entries.Add(entry);
            if (entry.IsMe) me = entry;
        }
        return Ok(new ArcadeGameLeaderboard(entries, me));
    }

    [HttpPost("runs"), RequestSizeLimit(1024)]
    public async Task<IActionResult> Start(string game, CancellationToken ct)
    {
        if (!TrySubject(out var subject)) return Unauthorized();
        if (!ExpectedSubject(subject, required: true)) return Conflict(new { error = "account_changed" });
        var version = ArcadeGameReplay.Version(game);
        if (version is null) return NotFound();
        var now = clock.GetUtcNow();
        var pending = await db.ArcadeGameRuns.AsNoTracking()
            .Where(run => run.UserSub == subject && run.Game == game && run.CompletedAtUtc == null)
            .Select(run => new { run.Id, run.ExpiresAtUtc }).ToArrayAsync(ct);
        var expired = pending.Where(run => run.ExpiresAtUtc <= now).Select(run => run.Id).ToArray();
        if (expired.Length > 0)
            await db.ArcadeGameRuns.Where(run => expired.Contains(run.Id) && run.CompletedAtUtc == null).ExecuteDeleteAsync(ct);
        var run = new ArcadeGameRun
        {
            Id = Guid.NewGuid(), UserSub = subject, Game = game,
            Seed = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(sizeof(uint))),
            RulesVersion = version, CreatedAtUtc = now, ExpiresAtUtc = now + SessionLifetime
        };
        db.ArcadeGameRuns.Add(run);
        await db.SaveChangesAsync(ct);
        return Ok(new ArcadeGameStart(run.Id, checked((uint)run.Seed), version, run.ExpiresAtUtc));
    }

    // Finishing publishes the verified result; the Arcade UI announces automatic saving before play.
    [HttpPost("runs/{id:guid}/finish"), RequestSizeLimit(3 * 1024 * 1024)]
    public async Task<IActionResult> Finish(string game, Guid id, ArcadeGameFinish request, CancellationToken ct)
    {
        if (!TrySubject(out var subject)) return Unauthorized();
        if (!ExpectedSubject(subject, required: true)) return Conflict(new { error = "account_changed" });
        var version = ArcadeGameReplay.Version(game);
        if (version is null) return NotFound();
        if (!ArcadeGameReplay.ValidInput(request)) return BadRequest(new { error = "invalid_replay" });
        var run = await db.ArcadeGameRuns.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == id && row.UserSub == subject && row.Game == game, ct);
        if (run is null) return NotFound(new { error = "run_not_found" });
        var hash = ArcadeGameReplay.Hash(request);
        if (run.CompletedAtUtc is not null) return Saved(run, hash);
        if (request.RulesVersion != run.RulesVersion || run.RulesVersion != version)
            return BadRequest(new { error = "rules_version_mismatch" });
        var now = clock.GetUtcNow();
        if (now >= run.ExpiresAtUtc) return StatusCode(StatusCodes.Status410Gone, new { error = "run_expired" });
        var name = await db.ProfileNames.AsNoTracking().Where(profile => profile.UserSub == subject)
            .Select(profile => profile.DisplayName).SingleOrDefaultAsync(ct);
        if (!IsRankingName(name)) return UnprocessableEntity(new { error = "display_name_required" });
        if (run.Seed < uint.MinValue || run.Seed > uint.MaxValue
            || !ArcadeGameReplay.TryReplay(game, (uint)run.Seed, request, out var result) || result is null)
            return BadRequest(new { error = "invalid_replay" });
        if (now - run.CreatedAtUtc + TimingTolerance < TimeSpan.FromMilliseconds(result.DurationMs))
            return UnprocessableEntity(new { error = "replay_too_fast" });

        var written = await db.ArcadeGameRuns.Where(row => row.Id == id && row.UserSub == subject && row.Game == game
                && row.CompletedAtUtc == null
                && db.ProfileNames.Any(profile => profile.UserSub == subject && profile.DisplayName == name))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(row => row.CompletedAtUtc, (DateTimeOffset?)now)
                .SetProperty(row => row.PublishedProfileSub, (Guid?)subject)
                .SetProperty(row => row.Score, (int?)result.Score)
                .SetProperty(row => row.DurationMs, (long?)result.DurationMs)
                .SetProperty(row => row.Level, (int?)result.Level)
                .SetProperty(row => row.ReplayHash, hash), ct);
        if (written == 1) return Ok(result);
        run = await db.ArcadeGameRuns.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == id && row.UserSub == subject && row.Game == game, ct);
        if (run?.CompletedAtUtc is not null) return Saved(run, hash);
        return UnprocessableEntity(new { error = "display_name_required" });
    }

    private IActionResult Saved(ArcadeGameRun run, string hash) => run.ReplayHash == hash
        && run.Score is int score && run.DurationMs is long duration && run.Level is int level
        ? Ok(new ArcadeGameResult(score, duration, level))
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

    private sealed record RankedRun(Guid Id, Guid UserSub, string DisplayName, int Score, long DurationMs, int Level);
}
