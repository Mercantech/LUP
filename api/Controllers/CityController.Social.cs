using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts.City;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

public sealed partial class CityController
{
    [HttpGet("players")]
    public async Task<IActionResult> Players([FromQuery] string? q, CancellationToken ct, [FromQuery] int offset = 0)
    {
        if (Subject is not Guid sub) return Unauthorized();
        if (offset < 0) return Invalid("Ugyldig side.");
        if (q?.Length > 80) return Invalid("Søg med et kortere navn.");
        var mine = await MyId(sub, ct);
        var day = CityRules.Today(clock.GetUtcNow());
        var query = Directory().Where(player => player.Id != mine);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLowerInvariant();
            query = query.Where(player =>
                (player.Name == null || player.Name == "" || player.Name.Contains("@")
                    ? "by " + player.Id.ToString().Substring(0, 6).ToLower()
                    : player.Name.ToLower()).Contains(term));
        }
        var players = await (from player in query
            join sent in db.CityFriendships.Where(f => f.SenderId == mine)
                on player.Id equals sent.RecipientId into sentRequests
            from sent in sentRequests.DefaultIfEmpty()
            join received in db.CityFriendships.Where(f => f.RecipientId == mine)
                on player.Id equals received.SenderId into receivedRequests
            from received in receivedRequests.DefaultIfEmpty()
            let order = received != null && !received.Accepted ? 0
                : received != null || sent != null && sent.Accepted ? 1 : sent != null ? 2 : 3
            orderby order, player.Name, player.Id
            select new
            {
                player.Id, player.Name, player.Districts, Order = order,
                GiftSent = db.CityGifts.Any(g => g.SenderId == mine && g.RecipientId == player.Id && g.Day == day)
            }).Skip(offset).Take(100).ToListAsync(ct);
        return Ok(players.Select(p => new CityPlayer(p.Id, Display(p.Name, p.Id), p.Districts,
            p.Order switch { 0 => "incoming", 1 => "friend", 2 => "outgoing", _ => "none" }, p.GiftSent)).ToArray());
    }

    [HttpGet("visit/{cityId:guid}")]
    public async Task<IActionResult> Visit(Guid cityId, CancellationToken ct)
    {
        if (Subject is not Guid sub) return Unauthorized();
        var profile = await db.Cities.AsNoTracking().SingleOrDefaultAsync(p => p.Id == cityId, ct);
        if (profile is null) return Missing();
        var now = clock.GetUtcNow();
        var state = Read(profile, now);
        var mine = await MyId(sub, ct);
        var name = await db.ProfileNames.Where(n => n.UserSub == profile.UserSub)
            .Select(n => n.DisplayName).SingleOrDefaultAsync(ct);
        var friendship = await Between(mine, cityId).AsNoTracking().SingleOrDefaultAsync(ct);
        var relation = mine == cityId ? "self" : friendship is null ? "none" : friendship.Accepted ? "friend"
            : friendship.SenderId == mine ? "outgoing" : "incoming";
        var day = CityRules.Today(now);
        var sent = relation == "friend" && await db.CityGifts
            .AnyAsync(g => g.SenderId == mine && g.RecipientId == cityId && g.Day == day, ct);
        var player = new CityPlayer(cityId, Display(name, cityId), state.Districts, relation, sent);
        // Never send the owner state, balances, account identifier or inventory to a visitor.
        var buildings = state.Buildings.Select(b => new CityBuilding(b.Id)
        {
            X = b.X, Y = b.Y, Hired = b.Hired, Level = b.Level, BonusTicks = b.BonusTicks
        }).ToArray();
        return Ok(new CityVisit(player, buildings, state.Tiles, CityRules.BonusesLeft(state, now)));
    }

    private Task<Guid> MyId(Guid sub, CancellationToken ct) =>
        db.Cities.Where(c => c.UserSub == sub).Select(c => c.Id).SingleOrDefaultAsync(ct);

    private sealed class PlayerName
    {
        public Guid Id { get; init; }
        public string? Name { get; init; }
        public int Districts { get; init; }
    }

    private IQueryable<PlayerName> Directory() =>
        from city in db.Cities
        join profile in db.ProfileNames on city.UserSub equals profile.UserSub into names
        from profile in names.DefaultIfEmpty()
        select new PlayerName { Id = city.Id, Name = profile.DisplayName, Districts = city.Districts };

    private IQueryable<CityFriendship> Between(Guid a, Guid b) =>
        db.CityFriendships.Where(f => f.SenderId == a && f.RecipientId == b || f.SenderId == b && f.RecipientId == a);

    private async Task<IActionResult?> SocialChange(CitySocialRequest command, Guid mine, CityState state,
        CityProfile other, DateTimeOffset now, CancellationToken ct)
    {
        var friendship = await Between(mine, other.Id).SingleOrDefaultAsync(ct);
        switch (command.Kind)
        {
            case "request":
                if (friendship is not null) return Invalid("Der er allerede et venskab eller en åben anmodning.");
                db.CityFriendships.Add(new CityFriendship { SenderId = mine, RecipientId = other.Id });
                return null;
            case "accept":
            case "decline":
                if (friendship is not { Accepted: false } || friendship.RecipientId != mine)
                    return Invalid("Du har ingen åben anmodning fra spilleren.");
                if (command.Kind == "accept") friendship.Accepted = true;
                else db.CityFriendships.Remove(friendship);
                return null;
            case "remove":
                if (friendship is null) return Invalid("Venskabet findes ikke.");
                db.CityFriendships.Remove(friendship);
                return null;
            case "gift":
            case "bonus":
                if (friendship is not { Accepted: true })
                    return StatusCode(403, new CityError("friends_only", "I skal være venner for at hjælpe hinanden."));
                break;
            default:
                return Invalid("Ukendt vennehandling.");
        }

        var recipient = Read(other, now);
        if (command.Kind == "bonus")
        {
            if (CityRules.GiveBonus(recipient, command.Id, now) is { } problem) return Invalid(problem);
        }
        else
        {
            var day = CityRules.Today(now);
            const int amount = CityLimits.GiftQuantity;
            if (await db.CityGifts.AnyAsync(g => g.SenderId == mine && g.RecipientId == other.Id && g.Day == day, ct))
                return Invalid("Du har allerede sendt en gave til denne ven i dag.");
            if (!CityRules.IsItem(command.Id) || state.Inventory[command.Id] < amount)
                return Invalid("Du har ikke nok af varen.");
            if (!CityRules.CanReceive(recipient, command.Id, amount))
                return Invalid("Din ven mangler plads på lageret til denne vare.");
            state.Inventory[command.Id] -= amount;
            recipient.Inventory[command.Id] += amount;
            db.CityGifts.Add(new CityGift
            {
                SenderId = mine, RecipientId = other.Id, Day = day, ItemId = command.Id, Quantity = amount
            });
        }
        Write(other, recipient);
        return null;
    }
}
