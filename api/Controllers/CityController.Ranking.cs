using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts.City;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

public sealed partial class CityController
{
    [HttpGet("ranking")]
    public async Task<IActionResult> Ranking(string category, string scope, Guid? holdId, CancellationToken ct)
    {
        if (Subject is not Guid sub) return Unauthorized();
        if (category is not ("size" or "production" or "milestones" or "weekly"))
            return Invalid("Vælg en rangliste.");
        var query = db.Cities.AsNoTracking().Where(p => p.Ranked);
        switch (scope)
        {
            case "all":
                break;
            case "friends":
                var mine = await MyId(sub, ct);
                query = query.Where(p => p.Id == mine || db.CityFriendships.Any(f => f.Accepted &&
                    (f.SenderId == mine && f.RecipientId == p.Id || f.RecipientId == mine && f.SenderId == p.Id)));
                break;
            case "hold":
                if (holdId is not Guid hold || !await new CourseAccess(db).CanAccessAsync(hold, User, ct))
                    return StatusCode(403, new CityError("hold_access", "Du har ikke adgang til holdet."));
                query = query.Where(p => db.Memberships.Any(m => m.HoldId == hold && m.UserSub == p.UserSub));
                break;
            default:
                return Invalid("Vælg en gyldig gruppe.");
        }

        var now = clock.GetUtcNow();
        var rows = from profile in query
                   join name in db.ProfileNames on profile.UserSub equals name.UserSub into names
                   from name in names.DefaultIfEmpty()
                   select new { Profile = profile, name.DisplayName };
        var scores = new List<(Guid Id, string Name, long Score, bool IsMe)>();
        await foreach (var row in rows.AsAsyncEnumerable().WithCancellation(ct))
        {
            // Ranking is a projection. Never persist progress or renew a production deadline here.
            var state = category is "weekly" or "milestones" ? Read(row.Profile, now) : Decode(row.Profile);
            long score = category switch
            {
                "size" => CityRules.Size(state),
                "production" => CityRules.ProductionRate(state),
                "milestones" => CityRules.Milestones(state),
                _ => state.WeekProduction
            };
            scores.Add((row.Profile.Id, Display(row.DisplayName, row.Profile.Id), score, row.Profile.UserSub == sub));
        }
        var entries = new List<CityRankEntry>(50);
        CityRankEntry? own = null;
        long? previous = null;
        int position = 0, rank = 0;
        foreach (var row in scores.OrderByDescending(s => s.Score).ThenBy(s => s.Name).ThenBy(s => s.Id))
        {
            position++;
            if (previous != row.Score) rank = position;
            previous = row.Score;
            if (position > 50 && !row.IsMe) continue;
            var entry = new CityRankEntry(rank, row.Id, row.Name, row.Score, row.IsMe);
            if (position <= 50) entries.Add(entry);
            if (row.IsMe) own = entry;
        }
        return Ok(new CityRanking(entries, own));
    }
}
