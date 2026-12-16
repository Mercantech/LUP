using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Notebooks;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Learning;

/// <summary>One calendar per project. Opening a long course never creates thousands of
/// empty documents. A day is identified by its local date, never by a 24-hour offset.</summary>
internal sealed record ProjectLogPeriod
{
    public Guid ProjectId { get; init; }
    public Guid HoldId { get; init; }
    public string Name { get; init; } = "";
    public DateTimeOffset Created { get; init; }
    public DateOnly? Start { get; init; }
    public DateOnly? End { get; init; }
    public bool Paused { get; init; }

    internal (DateOnly First, DateOnly Last) Bounds(DateOnly today)
    {
        var created = NotebookPeriods.LocalDay(Created);
        var first = Start ?? (created > today ? today : created);
        if (End is DateOnly end && first > end) first = end;
        return (first, End ?? (today < first ? first : today));
    }

    internal bool Includes(DateOnly date, DateOnly today)
    {
        var (first, last) = Bounds(today);
        return first <= date && date <= last;
    }
}

internal static class ProjectLogQuests
{
    internal const string Requirement = "logbook";
    private static readonly TimeZoneInfo Denmark = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");

    internal static IQueryable<ProjectLogPeriod> Periods(AppDbContext db, IQueryable<GroupProject> projects)
    {
        var courses = from relation in db.GroupProjectCourses
                      join course in db.TeachingCourses on relation.CourseId equals course.Id
                      where !course.Archived && course.Published
                      select new { relation.ProjectId, course.HoldId, course.StartsOn, course.EndsOn };
        return from p in projects
               join s in db.ProjectHoldSettings on p.HoldId equals s.HoldId into settings
               from s in settings.DefaultIfEmpty()
               select new ProjectLogPeriod
               {
                   ProjectId = p.Id, HoldId = p.HoldId, Name = p.Group.Name, Created = p.CreatedAtUtc,
                   Start = p.StartsOn ?? courses.Where(c => c.HoldId == p.HoldId && c.ProjectId == p.Id)
                       .Min(c => c.StartsOn) ?? s.StartsOn,
                   End = p.EndsOn ?? courses.Where(c => c.HoldId == p.HoldId && c.ProjectId == p.Id)
                       .Max(c => c.EndsOn) ?? s.EndsOn,
                   Paused = s != null && s.AutomationPaused
               };
    }

    // Only today's personal task belongs in the overview. Older receipts and comments
    // are still accessible by id. Dated entries remain available in the notebook.
    internal static IQueryable<LearningQuest> Current(AppDbContext db, IQueryable<LearningQuest> quests, DateOnly today)
    {
        var periods = Periods(db, ProjectAccess.Active(db));
        return quests.Where(q => q.LogbookProjectId == null || q.OccurrenceDate == today &&
            periods.Any(p => p.ProjectId == q.LogbookProjectId && p.HoldId == q.HoldId &&
                (p.Start == null || p.Start <= today) && (p.End == null || p.End >= today)));
    }

    internal static DateTimeOffset Midnight(DateOnly day) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), Denmark);

    internal static IQueryable<LearningQuest> OnDay(AppDbContext db, Guid id, DateOnly day) =>
        db.LearningQuests.Where(q => q.LogbookProjectId == id && q.OccurrenceDate == day);

    // Every writer takes the group and project locks in the same order as project edits.
    internal static async Task LockAsync(AppDbContext db, Guid id, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction == null) throw new InvalidOperationException("Logbook writes require a transaction.");
        await db.LearningGroups.Where(g => g.Id == id).ExecuteUpdateAsync(s => s.SetProperty(g => g.Version, g => g.Version), ct);
        await db.GroupProjects.Where(p => p.Id == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Version, p => p.Version), ct);
    }

    internal static async Task<LearningQuest> GetOrCreateLockedAsync(AppDbContext db, ProjectLogPeriod period,
        DateOnly today, CancellationToken ct)
    {
        var existing = await OnDay(db, period.ProjectId, today).SingleOrDefaultAsync(ct);
        if (existing != null) return existing;
        var quest = QuestDefinition.Create(new(period.HoldId, $"Skriv logbog · {period.Name} · {today:dd.MM.yyyy}",
            "Skriv i din egen logbog under projektets Notesbog. Fortæl, hvad du har lavet, hvad du har lært, og hvad du vil arbejde videre med. Gem på dagens dato, og indløs belønningen under Mine quests.",
            "individual", true, Midnight(today.AddDays(1)).AddSeconds(-1), Kind: "daily", Required: false));
        quest.LogbookProjectId = period.ProjectId;
        quest.ProjectRequirement = Requirement;
        quest.OccurrenceDate = today;
        db.LearningQuests.Add(quest);
        await db.SaveChangesAsync(ct);
        return quest;
    }

    internal static async Task<bool> EnsureAsync(AppDbContext db, Guid id, DateOnly today, CancellationToken ct)
    {
        if (await OnDay(db, id, today).AnyAsync(ct)) return false;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(db, id, ct);
        var active = ProjectAccess.Active(db).Where(p => p.Id == id && p.Group.Members.Any());
        var period = await Periods(db, active).SingleOrDefaultAsync(ct);
        if (period == null || period.Paused || !period.Includes(today, today)) return false;
        if (await OnDay(db, id, today).AnyAsync(ct)) return false;
        await GetOrCreateLockedAsync(db, period, today, ct);
        await tx.CommitAsync(ct);
        return true;
    }

    // A project without an end date gets an open-ended calendar and a daily quest on
    // demand. Do not accumulate unattended daily tasks for undated, dormant projects.
    internal static async Task<int> ProvisionAsync(AppDbContext db, DateOnly today, CancellationToken ct,
        IQueryable<GroupProject>? studentProjects = null)
    {
        var onDemand = studentProjects != null;
        var missing = (studentProjects ?? ProjectAccess.Active(db)).Where(p => p.Group.Members.Any() &&
            !db.LearningQuests.Any(q => q.LogbookProjectId == p.Id && q.OccurrenceDate == today));
        var periods = await Periods(db, missing).Where(p => !p.Paused && (p.End >= today || onDemand && p.End == null) &&
            (p.Start == null || p.Start <= today)).Select(p => p.ProjectId).ToArrayAsync(ct);
        int created = 0;
        foreach (var projectId in periods)
        {
            if (await EnsureAsync(db, projectId, today, ct)) created++;
            if (!onDemand) db.ChangeTracker.Clear();
        }
        return created;
    }
}

internal sealed class ProjectLogbookWorker(IServiceScopeFactory services, ILogger<ProjectLogbookWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var today = NotebookPeriods.LocalDay(DateTimeOffset.UtcNow);
            try
            {
                await using var scope = services.CreateAsyncScope();
                await ProjectLogQuests.ProvisionAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), today, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogError(ex, "Could not prepare daily project logbooks"); }
            var untilTomorrow = ProjectLogQuests.Midnight(today.AddDays(1)) - DateTimeOffset.UtcNow;
            await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(untilTomorrow.TotalSeconds, 1, 900)), stoppingToken);
        }
    }
}
