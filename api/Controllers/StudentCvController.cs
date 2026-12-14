using System.Text.Json;
using System.Net.Http.Headers;
using Mercantec.Tech.Api.Integrations.Lectio;
using Mercantec.Tech.Api.Students;
using Mercantec.Tech.Api.Classroom;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.DailyGames;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Wordle;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/me/cv"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StudentCvController(AppDbContext db, TimeProvider clock, LectioCollectorClient collector) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        var saved = await db.StudentCvDrafts.AsNoTracking().SingleOrDefaultAsync(d => d.UserSub == sub, ct);
        var draft = saved is null ? new CvDraft(await db.ProfileNames.Where(n => n.UserSub == sub)
            .Select(n => n.DisplayName).FirstOrDefaultAsync(ct) ?? UserClaims.EditorName(User) ?? "", "", "", "", [], [])
            : JsonSerializer.Deserialize<CvDraft>(saved.Content)!;

        var bearer = !UserClaims.IsTeacher(User) && AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var header)
            && header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) ? header.Parameter : null;
        var education = await new CvEducationReader(db, collector).Read(sub, bearer, WordleRules.LocalDate(clock.GetUtcNow()), ct);
        return Ok(new StudentCv(sub, saved?.Version ?? Guid.Empty, draft, await ReadWork(sub, ct), await ReadBadges(sub, ct), education));
    }

    private async Task<CvItem[]> ReadWork(Guid sub, CancellationToken ct)
    {
        var memberships = db.Memberships.Where(m => m.UserSub == sub).Select(m => m.Id);
        var revisions = await db.SubmissionRevisions.Where(r => r.Participants.Any(p =>
            p.UserSub == sub || p.UserSub == null && memberships.Contains(p.MembershipId)))
            .Select(r => new { r.SubmissionId, r.Number, r.SubmittedAtUtc, r.Submission.Quest.Title,
                r.Submission.Quest.GameDesignSlot, r.Submission.GroupId }).ToArrayAsync(ct);
        var workspaces = await ClassroomEnrollments.ForStudent(db, sub)
            .Where(e => e.Status == "active" && e.Workspace.RepositoryId != null && e.Workspace.SubmissionId != null)
            .Select(e => new { SubmissionId = e.Workspace.SubmissionId!.Value, e.WorkspaceId })
            .ToDictionaryAsync(e => e.SubmissionId, e => (Guid?)e.WorkspaceId, ct);
        var projects = await Learning.ProjectAccess.Active(db).Where(p => p.Group.Members.Any(m => m.Membership.UserSub == sub))
            .Select(p => p.Id).ToArrayAsync(ct);
        var work = revisions.GroupBy(r => r.SubmissionId).Select(g => g.MaxBy(r => r.Number)!)
            .Select(r => new CvItem($"quest-{r.SubmissionId}", r.Title,
                (r.GameDesignSlot.HasValue ? "Game Design · " : "") + (r.GroupId.HasValue ? "Gruppeaflevering" : "Individuel aflevering"),
                Date: LocalDate(r.SubmittedAtUtc), GitHubWorkspaceId: workspaces.GetValueOrDefault(r.SubmissionId),
                GroupProjectId: r.GroupId is Guid id && projects.Contains(id) ? id : null)).ToList();
        var games = await db.UploadedGames.Where(g => g.OwnerSub == sub)
            .Select(g => new { g.Id, g.Title, g.CreatedAtUtc }).ToArrayAsync(ct);
        work.AddRange(games.Select(g => new CvItem($"project-{g.Id}", g.Title, "Uploadet spilprojekt", Date: LocalDate(g.CreatedAtUtc))));

        var checks = await db.KnowledgeCheckAttempts.Where(a => a.UserSub == sub && a.SubmittedAtUtc != null)
            .GroupBy(a => new { a.PublicationId, a.Publication.Version.Title })
            .Select(g => new { g.Key.PublicationId, g.Key.Title, Completed = g.Max(a => a.SubmittedAtUtc!.Value) }).ToArrayAsync(ct);
        work.AddRange(checks.Select(c => new CvItem($"check-{c.PublicationId}", c.Title, "Gennemført videnstjek", Date: LocalDate(c.Completed))));
        return work.OrderByDescending(w => w.Date).ThenBy(w => w.Title).ToArray();
    }

    private async Task<CvItem[]> ReadBadges(Guid sub, CancellationToken ct)
    {
        var earned = await db.AccountBadges.AsNoTracking().Where(b => b.UserSub == sub && b.Status == "earned")
            .OrderByDescending(b => b.UpdatedUtc).ThenBy(b => b.Id).ToArrayAsync(ct);
        var badges = new List<CvItem>();
        foreach (var award in earned)
        {
            var badge = BadgeCatalog.Find(award.BadgeId);
            var title = badge?.Name ?? award.BadgeId;
            if (badge?.Levels > 1) title += $" · Niveau {award.Rank}";
            var image = badge is null ? null : badge.Levels == 1 ? $"/images/badges/{badge.Id}.svg" : $"/images/badges/{badge.Id}-{award.Rank}.svg";
            badges.Add(new($"badge-{award.Id}", title, badge?.Description ?? "Tildelt badge", award.Evidence, LocalDate(award.UpdatedUtc), image, award.ShareToken));
        }
        var progress = await new DailyGameProgressService(db).Overview(sub, WordleRules.LocalDate(clock.GetUtcNow()), ct);
        foreach (var game in progress.Games)
        {
            var definition = DailyGameProgressCatalog.Find(game.Game)!;
            foreach (var days in DailyGameProgressCatalog.BadgeMilestones.Where(d => d <= game.BestStreak))
            {
                badges.Add(new(DailyGameProgressCatalog.BadgeId(game.Game, days), definition.Title + " · " + DailyGameProgressCatalog.BadgeTierName(days),
                    $"Gennemført {days} dage i træk.", Image: DailyGameProgressCatalog.BadgeArtPath(game.Game, days)));
            }
        }
        return badges.ToArray();
    }

    private static DateOnly LocalDate(DateTimeOffset date) => WordleRules.LocalDate(date);
    private static DateOnly LocalDate(DateTime date) => LocalDate(new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc)));

    [HttpPut]
    public async Task<IActionResult> Save(SaveCv request, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        if (sub != request.Subject) return Conflict();
        var d = request.Draft;
        if (d is null || d.Name is not { Length: <= 200 } || d.Contact is not { Length: <= 300 } ||
            d.Summary is not { Length: <= 2000 } || d.Experience is not { Length: <= 4000 } ||
            d.Samspil is { } section && (!SamspilResult.IsValidCode(section.Code) || section.Text is not { Length: <= CvSamspil.MaxLength }) ||
            d.AdditionalSubjects is { Length: > 1000 } || !CvEducationDates.Valid(d.EducationStart, d.EducationEnd, WordleRules.LocalDate(clock.GetUtcNow())) ||
            d.Excluded is null || d.Contributions is null || d.Excluded.Any(k => k is not { Length: > 0 and <= 100 }) ||
            d.Contributions.Any(p => p.Key.Length is 0 or > 100 || p.Value is not { Length: <= 1000 })) return BadRequest();

        var row = await db.StudentCvDrafts.SingleOrDefaultAsync(x => x.UserSub == sub, ct);
        if ((row?.Version ?? Guid.Empty) != request.Version) return Conflict();
        if (row is null)
        {
            row = new StudentCvDraft { UserSub = sub };
            db.StudentCvDrafts.Add(row);
        }
        row.Content = JsonSerializer.Serialize(d);
        row.Version = Guid.NewGuid();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        { return Conflict(); }
        return Ok(row.Version);
    }
}
