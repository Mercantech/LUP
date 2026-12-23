using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Api.Services;
using Mercantec.Tech.Contracts.City;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/city"), EnableRateLimiting(CityServices.Policy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[RequestSizeLimit(4_096)]
public sealed partial class CityController(AppDbContext db, TimeProvider clock) : ControllerBase
{
    private Guid? Subject => User.Identity?.IsAuthenticated == true && UserClaims.GetSub(User) is Guid id &&
        id != Guid.Empty ? id : null;

    [HttpGet("me")]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        if (Subject is not Guid sub) return Unauthorized();
        var profile = await db.Cities.AsNoTracking().SingleOrDefaultAsync(p => p.UserSub == sub, ct);
        if (profile is null) return Missing();
        var now = clock.GetUtcNow();
        return Ok(await ViewOf(profile, Read(profile, now), now, ct));
    }

    [HttpGet("card")]
    public async Task<IActionResult> Card(CancellationToken ct)
    {
        if (Subject is not Guid sub) return Unauthorized();
        var profile = await db.Cities.AsNoTracking().SingleOrDefaultAsync(p => p.UserSub == sub && p.ShowCard, ct);
        if (profile is null) return Ok(new CityCard(false));
        var state = Read(profile, clock.GetUtcNow());
        var capacity = Enumerable.Range(0, state.Districts * 3).Where(CityRules.IsItem)
            .Sum(id => CityRules.Capacity(state, id));
        return Ok(new CityCard(true, state.Coins, CityRules.CoinsPerHour(state),
            state.Inventory.Sum() + state.Reserved.Sum(), capacity, CityRules.Status(state)));
    }

    [HttpPost("open")]
    public Task<IActionResult> Open(CityOpenRequest request, CancellationToken ct) =>
        Change(request, request.OperationId, request.Subject, null, ct);

    [HttpPost("action")]
    public Task<IActionResult> Act(CityActionRequest request, CancellationToken ct) =>
        Change(request, request.OperationId, request.Subject, request.Revision, ct);

    [HttpPost("settings")]
    public Task<IActionResult> Settings(CitySettingsRequest request, CancellationToken ct) =>
        Change(request, request.OperationId, request.Subject, request.Revision, ct);

    [HttpPost("social")]
    public Task<IActionResult> Social(CitySocialRequest request, CancellationToken ct) =>
        Change(request, request.OperationId, request.Subject, request.Revision, ct);

    [HttpPost("market")]
    public Task<IActionResult> Trade(CityMarketRequest request, CancellationToken ct) =>
        Change(request, request.OperationId, request.Subject, request.Revision, ct);

    // Every mutation of a city, including an incoming gift or sale, goes through the same
    // transaction boundary. A duplicate request returns the current view without extending time.
    private async Task<IActionResult> Change(object request, Guid operation, Guid? expected, long? revision, CancellationToken ct)
    {
        if (Subject is not Guid sub) return Unauthorized();
        if (expected is not null && sub != expected)
            return Conflict(new CityError("account_changed", "Kontoen er skiftet. Åbn din by igen."));
        if (operation == Guid.Empty || revision < 0)
            return Invalid("Ugyldig handling.");

        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            request.GetType().Name + JsonSerializer.Serialize(request))));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var otherId = Guid.Empty;
        if (request is CityOpenRequest)
        {
            var starter = CityRules.Create(clock.GetUtcNow());
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO city_profiles ("Id", "UserSub", "StateJson", "Districts", "ShowCard", "Ranked")
                VALUES ({Guid.NewGuid()}, {sub}, {JsonSerializer.Serialize(starter)}, {starter.Districts}, FALSE, FALSE)
                ON CONFLICT ("UserSub") DO NOTHING
                """, ct);
        }
        else if (request is CitySocialRequest social)
        {
            if (social.CityId == Guid.Empty) return Invalid("Vælg en by.");
            otherId = social.CityId;
        }
        else if (request is CityMarketRequest { Kind: "buy" } buy)
        {
            // Seller identity is immutable. Check whether the lot is still available after locking.
            otherId = await db.CityLots.Where(l => l.Id == buy.ListingId).Select(l => l.SellerId).SingleOrDefaultAsync(ct);
        }

        // All writers, including cancellations, lock the seller. Sorting prevents deadlocks
        // for simultaneous trades in opposite directions. SQLite serializes writers itself.
        var profiles = db.Database.IsNpgsql()
            ? await db.Cities.FromSqlInterpolated($"""
                SELECT * FROM city_profiles WHERE "UserSub" = {sub} OR "Id" = {otherId} ORDER BY "Id" FOR UPDATE
                """).ToListAsync(ct)
            : await db.Cities.Where(p => p.UserSub == sub || p.Id == otherId).ToListAsync(ct);
        var owner = profiles.SingleOrDefault(p => p.UserSub == sub);
        if (owner is null) return Missing();
        var other = profiles.SingleOrDefault(p => p.UserSub != sub);
        var now = clock.GetUtcNow();
        var previous = await db.CityReceipts.AsNoTracking()
            .SingleOrDefaultAsync(r => r.CityId == owner.Id && r.OperationId == operation, ct);
        if (previous is not null)
        {
            if (previous.Fingerprint != fingerprint)
                return Conflict(new CityError("operation_changed", "Handlingen er allerede brugt med andre oplysninger."));
            await tx.CommitAsync(ct);
            return Ok(await ViewOf(owner, Read(owner, now), now, ct));
        }

        var state = Decode(owner);
        if (revision is not null && revision != state.Revision)
            return Conflict(new CityError("city_changed", "Byen er ændret. Hent den seneste version og prøv igen."));
        var reachedLimit = now >= state.ActiveUntil;
        CityRules.Advance(state, now);
        IActionResult? error;
        switch (request)
        {
            case CityOpenRequest:
                CityRules.Activate(state, now);
                break;
            case CityActionRequest action:
                if (action.Action is null || string.IsNullOrWhiteSpace(action.Action.Kind))
                    return Invalid("Vælg en gyldig handling.");
                var before = state.Coins;
                if (CityRules.Apply(state, action.Action, now) is { } problem) return Invalid(problem);
                // Discard the unsaved action if an older tab advertised a different price.
                if (action.Action.Kind is "upgrade" or "unlock" && action.ExpectedCost != before - state.Coins)
                    return Invalid("Prisen er ændret. Genindlæs siden, før du køber.");
                break;
            case CitySettingsRequest settings:
                owner.ShowCard = settings.ShowCard;
                owner.Ranked = settings.Ranked;
                break;
            case CitySocialRequest socialRequest:
                if (otherId == owner.Id) return Invalid("Vælg en anden spillers by.");
                if (other is null) return Missing();
                error = await SocialChange(socialRequest, owner.Id, state, other, now, ct);
                if (error is not null) return error;
                CityRules.Activate(state, now);
                break;
            case CityMarketRequest trade:
                error = await MarketChange(trade, owner.Id, state, other, now, ct);
                if (error is not null) return error;
                CityRules.Activate(state, now);
                break;
            default:
                return Invalid("Ukendt handling.");
        }
        long earned = state.TotalEarned - state.SeenEarned;
        long totalSold = state.Buildings.Where(b => !CityRules.IsItem(b.Id)).Sum(b => state.Produced[b.Id]);
        long totalMade = state.Produced.Sum() - totalSold;
        long sold = totalSold - state.SeenSold;
        long made = totalMade - state.SeenMade;
        state.SeenEarned = state.TotalEarned;
        state.SeenMade = totalMade;
        state.SeenSold = totalSold;
        Write(owner, state);
        db.CityReceipts.Add(new CityReceipt
        {
            CityId = owner.Id, OperationId = operation, Fingerprint = fingerprint, CreatedAtUtc = now.UtcDateTime
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        var view = await ViewOf(owner, state, now, ct);
        return Ok(request is CityOpenRequest
            ? view with { Earned = earned, Made = made, Sold = sold, ReachedLimit = reachedLimit }
            : view);
    }

    private static void Write(CityProfile profile, CityState state)
    {
        state.Revision++;
        profile.StateJson = JsonSerializer.Serialize(state);
        profile.Districts = state.Districts;
    }

    private static CityState Decode(CityProfile profile) =>
        JsonSerializer.Deserialize<CityState>(profile.StateJson) ?? throw new InvalidDataException("Missing city state.");

    private static CityState Read(CityProfile profile, DateTimeOffset now)
    {
        var state = Decode(profile);
        CityRules.Advance(state, now);
        return state;
    }

    private async Task<CityView> ViewOf(CityProfile owner, CityState state, DateTimeOffset now,
        CancellationToken ct)
    {
        var name = await db.ProfileNames.AsNoTracking().Where(p => p.UserSub == owner.UserSub)
            .Select(p => p.DisplayName).SingleOrDefaultAsync(ct);
        var holds = await new CourseAccess(db).AccessibleHolds(User).OrderBy(h => h.Name).ThenBy(h => h.Id)
            .Select(h => new CityHold(h.Id, h.Name)).ToArrayAsync(ct);
        return new(owner.UserSub, owner.Id, Display(name, owner.Id), state, owner.ShowCard, owner.Ranked,
            CityRules.BonusesLeft(state, now), holds, now);
    }

    private static string Display(string? name, Guid id) =>
        string.IsNullOrWhiteSpace(name) || name.Contains('@') ? "By " + id.ToString("N")[..6] : name;

    private NotFoundObjectResult Missing() => NotFound(new CityError("city_missing", "Byen findes ikke endnu."));
    private UnprocessableEntityObjectResult Invalid(string message) => UnprocessableEntity(new CityError("invalid", message));
}
