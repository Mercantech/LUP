using System.Data;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Avatars;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/quest-rewards")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class QuestRewardsController(AppDbContext db) : ControllerBase
{
    [HttpGet("me")]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        if (User.Identity?.IsAuthenticated != true || UserClaims.GetSub(User) is not Guid sub || sub == Guid.Empty)
            return Unauthorized();
        if (SubjectChanged(sub)) return Conflict(new { error = "account_changed" });

        // A claim on another tab must not split the wallet and receipts across
        // different snapshots. SQLite only supports serializable snapshots.
        await using var tx = await db.Database.BeginTransactionAsync(
            db.Database.IsNpgsql() ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct);
        var overview = await ReadOverview(sub, ct);
        await tx.CommitAsync(ct);
        return Ok(overview);
    }

    [HttpPost("{questId:guid}/claim")]
    public async Task<IActionResult> Claim(Guid questId, CancellationToken ct)
    {
        if (User.Identity?.IsAuthenticated != true || UserClaims.GetSub(User) is not Guid sub || sub == Guid.Empty)
            return Unauthorized();
        if (SubjectChanged(sub)) return Conflict(new { error = "account_changed" });

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var receipt = db.QuestGoldAwards.Where(a => a.UserSub == sub && a.QuestId == questId);
        var gold = await receipt.Select(a => (int?)a.Gold).SingleOrDefaultAsync(ct);
        if (gold is null) return NotFound();

        // Only one request can change this receipt. On wallet failure the
        // transaction also rolls back the claim and XP, keeping it retryable.
        var now = DateTimeOffset.UtcNow;
        var claimed = await receipt.Where(a => a.ClaimedAtUtc == null)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.ClaimedAtUtc, now), ct) == 1;
        if (claimed && !await AvatarWallet.TryAdjustGold(db, sub, gold.Value, ct))
            return Conflict(new { error = "wallet_limit" });

        var overview = await ReadOverview(sub, ct);
        await tx.CommitAsync(ct);
        return Ok(new QuestRewardClaimDto(claimed, overview));
    }

    private bool SubjectChanged(Guid sub) =>
        Request.Headers.TryGetValue("X-LUP-Reward-Subject", out var expected)
        && (!Guid.TryParse(expected.ToString(), out var id) || id != sub);

    private async Task<QuestRewardOverviewDto> ReadOverview(Guid sub, CancellationToken ct)
    {
        var (gold, _) = await AvatarWallet.Read(db, sub, ct);
        var awards = await db.QuestGoldAwards.AsNoTracking().Where(a => a.UserSub == sub)
            .Select(a => new { a.QuestId, a.Title, a.Gold, a.Xp, a.AwardedAtUtc, a.ClaimedAtUtc })
            .ToArrayAsync(ct);
        var claimed = awards.Where(a => a.ClaimedAtUtc != null).ToArray();
        var pending = awards.Where(a => a.ClaimedAtUtc == null)
            .OrderByDescending(a => a.AwardedAtUtc).ThenBy(a => a.QuestId)
            .Select(a => new QuestRewardDto(a.QuestId, a.Title ?? "Løst quest", a.Gold, a.Xp, a.AwardedAtUtc))
            .ToArray();
        return new(sub, gold, claimed.Sum(a => (long)a.Xp), pending, claimed.Select(a => a.QuestId).ToArray());
    }
}
