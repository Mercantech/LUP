using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Ctf;

public static class CtfStandings
{
    private static readonly TimeZoneInfo Denmark = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");

    public static DateTime Since(string period, DateTime nowUtc)
    {
        if (period == "all") return DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc);
        var date = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, Denmark).Date;
        var start = period switch
        {
            "week" => date.AddDays(-((int)date.DayOfWeek + 6) % 7),
            "month" => new DateTime(date.Year, date.Month, 1),
            "year" => new DateTime(date.Year, 1, 1),
            _ => throw new ArgumentOutOfRangeException(nameof(period))
        };
        return TimeZoneInfo.ConvertTimeToUtc(start, Denmark);
    }

    private static CtfBoardRow[] Rank(IEnumerable<CtfBoardRow> rows, bool timed)
    {
        var sorted = rows.OrderByDescending(r => r.Points).ThenBy(r => timed ? r.LastScoreUtc : null)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        for (var i = 0; i < sorted.Length; i++)
        {
            var tied = i > 0 && sorted[i].Points == sorted[i - 1].Points
                && (!timed || sorted[i].LastScoreUtc == sorted[i - 1].LastScoreUtc);
            sorted[i] = sorted[i] with { Place = tied ? sorted[i - 1].Place : i + 1 };
        }
        return sorted;
    }

    public static async Task<CtfBoard> PersonalAsync(AppDbContext db, Guid sub, Guid? holdId, string period, CancellationToken ct)
    {
        var since = Since(period, DateTime.UtcNow);
        var profiles = db.CtfProfiles.Where(x => !x.Hidden);
        if (holdId != null)
            profiles = profiles.Where(p => db.Memberships.Any(m => m.UserSub == p.UserSub && m.HoldId == holdId));
        var scores = await (from p in profiles
                            join score in db.CtfProgress on p.UserSub equals score.OwnerId
                            where score.Personal && score.CompletedAtUtc >= since
                            group score by new { p.Alias, p.UserSub } into g
                            select new { g.Key.Alias, g.Key.UserSub, Total = g.Sum(x => (long)x.Points), Count = g.Count() })
            .ToListAsync(ct);
        var rows = scores.Select(r => new CtfBoardRow(0, r.Alias, r.Total, r.Count, null, r.UserSub == sub, []));
        return new("Samlet rangliste", false, false, Rank(rows, false));
    }

    public static async Task<CtfBoard?> EventAsync(AppDbContext db, Guid sub, Guid id, CancellationToken ct)
    {
        var game = await db.CtfEvents.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, ct);
        if (game == null) return null;
        var scores = await (from a in db.CtfActivities
                            join p in db.CtfProgress on a.Id equals p.ActivityId
                            where a.EventId == id && p.Points > 0
                            group p by p.OwnerId into g
                            select new { Owner = g.Key, Points = g.Sum(x => (long)x.Points), Count = g.Count(),
                                Last = g.Max(x => x.CompletedAtUtc) }).ToDictionaryAsync(x => x.Owner, ct);
        var members = await (from m in db.CtfEventMembers
                             join profile in db.CtfProfiles on m.UserSub equals profile.UserSub
                             where m.EventId == id && m.LeftAtUtc == null
                             orderby profile.Alias
                             select new { m.UserSub, m.TeamId, profile.Alias }).ToListAsync(ct);
        CtfBoardRow Row(Guid key, string name, bool mine, string[] users)
        {
            var s = scores.GetValueOrDefault(key);
            return new(0, name, s?.Points ?? 0, s?.Count ?? 0, s?.Last, mine, users);
        }
        var rows = new List<CtfBoardRow>();
        if (game.TeamMode)
        {
            var rosters = members.ToLookup(m => m.TeamId);
            var teams = await db.CtfTeams.AsNoTracking().Where(t => t.EventId == id).ToListAsync(ct);
            foreach (var t in teams)
            {
                var roster = rosters[t.Id];
                if (roster.Any() || scores.ContainsKey(t.Id))
                    rows.Add(Row(t.Id, t.Name, roster.Any(m => m.UserSub == sub), roster.Select(m => m.Alias).ToArray()));
            }
        }
        else
        {
            rows.AddRange(members.Select(m => Row(m.UserSub, m.Alias, m.UserSub == sub, [])));
            var prior = scores.Keys.Except(members.Select(m => m.UserSub)).ToArray();
            if (prior.Length > 0)
                foreach (var p in await db.CtfProfiles.Where(p => prior.Contains(p.UserSub)).ToListAsync(ct))
                    rows.Add(Row(p.UserSub, p.Alias, p.UserSub == sub, []));
        }
        return new(game.Title, game.TeamMode, DateTime.UtcNow >= game.EndsAtUtc, Rank(rows, true));
    }

    public static async Task<CtfTeamResult[]> MyTeamsAsync(AppDbContext db, Guid sub, CancellationToken ct)
    {
        var events = await (from m in db.CtfEventMembers
                            join e in db.CtfEvents on m.EventId equals e.Id
                            where e.TeamMode && e.EndsAtUtc <= DateTime.UtcNow && m.UserSub == sub
                                && m.TeamId != null && m.LeftAtUtc == null
                            orderby e.EndsAtUtc descending
                            select new { e.Id, e.Title, Team = m.TeamId!.Value }).ToArrayAsync(ct);
        if (events.Length == 0) return [];
        var ids = events.Select(e => e.Id).ToArray();
        var scores = await (from p in db.CtfProgress
                            join a in db.CtfActivities on p.ActivityId equals a.Id
                            where a.EventId.HasValue && ids.Contains(a.EventId.Value) && p.Points > 0
                            group p by p.OwnerId into g
                            select new { Id = g.Key, Score = g.Sum(x => (long)x.Points), Last = g.Max(x => x.CompletedAtUtc) })
            .ToDictionaryAsync(s => s.Id, ct);
        var teams = await db.CtfTeams.Where(t => ids.Contains(t.EventId))
            .Select(t => new { t.EventId, t.Id, t.Name }).ToListAsync(ct);
        var groups = teams.ToLookup(t => t.EventId);
        return events.Select(e =>
        {
            var mine = Rank(groups[e.Id].Select(t =>
            {
                var score = scores.GetValueOrDefault(t.Id);
                return new CtfBoardRow(0, t.Name, score?.Score ?? 0, 0, score?.Last, t.Id == e.Team, []);
            }), true).First(r => r.Mine);
            return new CtfTeamResult(e.Id, e.Title, mine.Name, mine.Place, mine.Points);
        }).ToArray();
    }
}
