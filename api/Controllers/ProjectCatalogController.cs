using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, AllowAnonymous, Route("api/projects/catalog")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ProjectCatalogController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct, [FromQuery] bool publicOnly = false)
    {
        // This projection intentionally cannot read LUP titles, people, courses or media.
        var published = await (from project in ProjectAccess.Active(db)
            join repo in db.ProjectRepositories on project.Id equals repo.ProjectId
            join org in ProjectGitService.Destinations(db) on repo.BindingId equals org.Id
            where org.HoldId == project.HoldId && !project.GitPaused && repo.IsPublic &&
                  repo.RepositoryId > 0 && repo.Status == "ready" && repo.Url != null && repo.FullName != null
            select new { project.Id, project.CreatedAtUtc, repo.FullName, repo.Url, repo.ProvisionName }).ToArrayAsync(ct);
        var groups = new Dictionary<Guid, ProjectCatalogItem>();
        foreach (var row in published)
        {
            if (RepositoryName(row.FullName, row.Url, ProjectGitDefaults.Organization) is not { } name) continue;
            var day = new DateTimeOffset(row.CreatedAtUtc.UtcDateTime.Date, TimeSpan.Zero);
            var subject = name == row.ProvisionName ? ProjectNames.PublicSubject(name, row.Id) : null;
            groups[row.Id] = new("group", name, null, null, subject, null, null, row.Url, true, day);
        }

        // View-as is a client-side preview. It may suppress personal rows but cannot switch identities.
        if (publicOnly || User.Identity?.IsAuthenticated != true || UserClaims.GetSub(User) is not Guid sub || sub == Guid.Empty)
            return Ok(Sorted(groups.Values));
        if (Request.Headers.TryGetValue(ProfileNameRules.SubjectHeader, out var expected) &&
            (!Guid.TryParse(expected.ToString(), out var account) || account != sub))
            return Conflict(new { error = "account_changed" });

        await AddGroups(groups, ct);
        var results = groups.Values.ToList();
        var courses = new CourseAccess(db);
        await AddDesign(results, courses, sub, ct);
        await AddGames(results, courses, sub, ct);
        return Ok(Sorted(results));
    }

    private async Task AddGroups(Dictionary<Guid, ProjectCatalogItem> groups, CancellationToken ct)
    {
        var links = from repo in db.ProjectRepositories
                    join org in db.ClassroomBindings on repo.BindingId equals org.Id
                    where repo.RepositoryId > 0 && org.OrganizationId > 0 && repo.Status == "ready"
                    select new { repo.ProjectId, org.HoldId, org.Login, repo.FullName, repo.Url, repo.IsPublic };
        var media = db.ProjectMedia.Where(m => db.ProjectMediaReceipts.Any(r =>
            r.ProjectId == m.ProjectId && r.UploadId == m.UploadId && r.FileAssetId == m.FileAssetId && r.State == "ready"));
        var rows = await (from p in new ProjectAccess(db).ReadableProjects(User)
            join link in links on new { ProjectId = p.Id, p.HoldId } equals new { link.ProjectId, link.HoldId } into repositories
            from repo in repositories.DefaultIfEmpty()
            select new
            {
                p.Id, p.Title, p.Description, p.CreatedAtUtc, p.GitPaused,
                GroupName = p.Group.Name, HoldName = p.Hold.Name,
                Subject = db.ProjectHoldSettings.Where(x => x.HoldId == p.HoldId).Select(x => x.SubjectName).FirstOrDefault()
                    ?? (from pc in db.GroupProjectCourses join c in db.TeachingCourses on pc.CourseId equals c.Id
                        where pc.ProjectId == p.Id && c.HoldId == p.HoldId && c.Published && !c.Archived
                        orderby c.Title select c.Title).FirstOrDefault() ?? p.Hold.Forloeb.Name,
                repo.Login, repo.FullName, repo.Url, IsPublic = (bool?)repo.IsPublic,
                CoverId = media.Where(m => m.ProjectId == p.Id && m.Kind == "image").OrderByDescending(m => m.Version)
                    .Select(m => (Guid?)m.FileAssetId).FirstOrDefault(),
                HasVideo = media.Any(m => m.ProjectId == p.Id && m.Kind == "video")
            }).ToArrayAsync(ct);
        foreach (var row in rows)
        {
            var url = !row.GitPaused && RepositoryName(row.FullName, row.Url, row.Login) != null ? row.Url : null;
            // Substitute the richer authorized card for the public entry, retaining one row per project.
            groups[row.Id] = new("group", row.Title, row.Description, row.GroupName, row.Subject, row.HoldName,
                $"/projects/group/{row.Id:D}", url, url != null && row.IsPublic == true, row.CreatedAtUtc, row.CoverId, row.HasVideo);
        }
    }

    private async Task AddDesign(List<ProjectCatalogItem> results, CourseAccess courses, Guid sub, CancellationToken ct)
    {
        var selected = db.LearningQuests.Where(q => q.GameDesignSlot != null);
        var visible = new QuestAudienceAccess(db).Readable(selected, sub);
        var managed = courses.AccessibleHolds(User, manageOnly: true);
        // A teacher can also open an empty setup page. Only a configured project belongs in the catalog.
        var holds = await db.Hold.Where(h => visible.Any(q => q.HoldId == h.Id) ||
                managed.Any(m => m.Id == h.Id) && selected.Any(q => q.HoldId == h.Id))
            .Select(h => new { h.Id, h.Name }).ToArrayAsync(ct);
        results.AddRange(holds.Select(h => new ProjectCatalogItem("design", $"Game Design · {h.Name}",
            null, null, "Game Design", h.Name, $"/projects/game-design/{h.Id:D}", null, false, null)));
    }

    private async Task AddGames(List<ProjectCatalogItem> results, CourseAccess courses, Guid sub, CancellationToken ct)
    {
        // UploadedGame contains validated private uploads. File sharing alone does not publish a game.
        var holds = courses.AccessibleHolds(User);
        var games = await db.UploadedGames.Where(g => g.OwnerSub == sub && g.FileAsset.OwnerSub == sub &&
                (g.FileAsset.HoldId == null || holds.Any(h => h.Id == g.FileAsset.HoldId)) &&
                !db.ProjectMediaReceipts.Any(m => m.FileAssetId == g.FileAssetId))
            .Select(g => new { g.Title, g.FileAssetId, g.CreatedAtUtc }).ToArrayAsync(ct);
        results.AddRange(games.Select(g => new ProjectCatalogItem("game", g.Title, null, null, null, null,
            $"/files/{g.FileAssetId:D}", null, false, new DateTimeOffset(DateTime.SpecifyKind(g.CreatedAtUtc, DateTimeKind.Utc)))));
    }

    private static string? RepositoryName(string? fullName, string? url, string? login)
    {
        if (fullName?.Split('/') is not [var owner, var name] || owner.Length is 0 or > 100 ||
            !owner.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') ||
            !string.Equals(owner, login, StringComparison.OrdinalIgnoreCase) ||
            name is "." or ".." || name.Length is 0 or > 100 ||
            !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') ||
            !string.Equals(url, $"https://github.com/{fullName}", StringComparison.OrdinalIgnoreCase)) return null;
        return name;
    }

    private static ProjectCatalogItem[] Sorted(IEnumerable<ProjectCatalogItem> items) => items
        .OrderBy(x => x.Title, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Path ?? x.RepositoryUrl, StringComparer.Ordinal)
        .ToArray();
}
