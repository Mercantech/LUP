using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Integrations.Azure;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Mercantec.Tech.Api.Olc;

public sealed class OlcTeachers(AppDbContext db, AzureGraphCalendarClient graph,
    IOptions<AzureGraphOptions> azure, IConfiguration configuration)
{
    public async Task<OlcTeacher> ReadAsync(string id, DateTimeOffset now, CancellationToken ct)
    {
        var name = id switch
        {
            "kasper" => "Kasper",
            "mathias" => "Mathias",
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };
        if (!azure.Value.ParseCalendarWriteTargets().TryGetValue(id, out var mailbox))
            throw new InvalidOperationException("OLC mangler en kalenderkobling.");

        var events = await graph.GetCalendarViewAsync(mailbox, now, now.AddDays(OlcTeacherSchedule.Days), ct);
        var ids = events.Where(e => !e.IsCancelled && !e.IsPrivate).Select(e => e.Id).ToArray();

        // A hold by itself never establishes who teaches it. Only match the current
        // appointment in this teacher's own calendar, not a moved/deleted copy.
        var linked = await (
            from copy in db.HoldCalendarOutlookCopies
            join activity in db.HoldCalendarEvents on copy.EventId equals activity.Id
            join hold in db.Hold on activity.HoldId equals hold.Id
            where !hold.Archived && activity.QuestId == null && copy.Mailbox == mailbox
                && copy.GraphEventId != null && ids.Contains(copy.GraphEventId)
            select new { copy.GraphEventId, activity.StartUtc, activity.EndUtc }
        ).ToListAsync(ct);
        var work = linked.Select(x => (x.GraphEventId!, x.StartUtc, x.EndUtc)).ToHashSet();
        var external = (configuration["Olc:ExternalLocations"] ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var schedule = new OlcTeacherSchedule(events, external, work);
        var (status, returnsAt) = schedule.At(now);
        return new(name, await AvatarAsync(id, mailbox, ct), status, returnsAt);
    }

    private async Task<string?> AvatarAsync(string id, string mailbox, CancellationToken ct)
    {
        var settings = configuration.GetSection($"Olc:Teachers:{id}");
        var subject = ResolveSubject(settings["Sub"], azure.Value.ParseTeacherUpnMap(), mailbox);
        if (subject == Guid.Empty) return null;
        if (subject == null)
        {
            var login = settings["GitHubLogin"]?.Trim().ToLowerInvariant();
            var matches = await (
                from account in db.GitHubAccountProfiles
                join teacher in db.NotebookProfiles on account.UserSub equals teacher.Sub
                where teacher.IsTeacher && (
                    (account.AuthEmail != null && account.AuthEmail.ToLower() == mailbox)
                    || (!string.IsNullOrEmpty(login) && account.AuthLogin != null && account.AuthLogin.ToLower() == login))
                select teacher.Sub
            ).Distinct().Take(2).ToArrayAsync(ct);
            if (matches.Length != 1) return null;
            subject = matches[0];
        }

        var avatar = await db.AvatarProfiles.Where(p => p.UserSub == subject)
            .Select(p => p.SelectedAvatarId).SingleOrDefaultAsync(ct);
        return AvatarEconomy.FindAvatar(avatar)?.Id;
    }

    // An ambiguous or invalid configured identity must not fall through to a weaker match.
    internal static Guid? ResolveSubject(string? configured, IReadOnlyDictionary<string, string> map, string mailbox)
    {
        if (!string.IsNullOrWhiteSpace(configured))
            return Guid.TryParse(configured, out var sub) ? sub : Guid.Empty;
        var ids = map.Where(pair => pair.Value.Equals(mailbox, StringComparison.OrdinalIgnoreCase)
                                    && Guid.TryParse(pair.Key, out _))
            .Select(pair => Guid.Parse(pair.Key)).Distinct().ToArray();
        return ids.Length switch { 0 => null, 1 => ids[0], _ => Guid.Empty };
    }
}
