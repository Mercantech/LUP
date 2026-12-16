using System.Net;
using System.Text.Json;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Integrations.OpenAI;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Api.Notebooks;
using Mercantec.Tech.Api.Storage;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/projects/group/{projectId:guid}/cover-preview")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ProjectCoverController(AppDbContext db, IObjectStorage storage, GitHubClassroomClient github,
    INotebookCoverGenerator generator, NotebookCoverArtwork artwork) : ControllerBase
{
    private const string SourceHeader = "X-LUP-Project-GitHub";

    // Inputs come from the server. An accepted preview goes through the normal
    // media upload, validation, participant snapshot and image quest exactly once.
    [HttpPost, RequestSizeLimit(1024)]
    [EnableRateLimiting(NotebookCoverGenerator.RateLimitPolicy)]
    public async Task<IActionResult> Preview(Guid projectId, [FromQuery] int? version, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub || sub == Guid.Empty || UserClaims.IsTeacher(User)) return NotFound();
        if (!Guid.TryParse(Request.Headers[NotebookCoverRules.SubjectHeader].ToString(), out var expected) || expected != sub)
            return Conflict(new { error = "account_changed" });
        var projects = new ProjectAccess(db).EditableProjects(User).Where(p => p.Id == projectId);
        var project = await projects.Select(p => new { p.Version, p.Description, p.HoldId, p.GitPaused }).SingleOrDefaultAsync(ct);
        if (project == null) return NotFound();
        if (project.Version != version) return Conflict(new { error = "project_changed" });
        var description = ProjectCoverSource.Excerpt(project.Description);
        if (description.Length == 0) return BadRequest(new { error = "project_description_required" });
        if (!generator.IsConfigured) return StatusCode(503, new { error = "image_generation_unavailable" });
        if (!storage.IsConfigured) return StatusCode(503, new { error = "object_storage_disabled" });

        var excerpts = new List<string> { description };
        var source = project.GitPaused ? "none" : await AddGitHubAsync(projectId, project.HoldId, excerpts, ct);
        const string title = "Projektbillede";
        try
        {
            // Do not infer the pupil's identity from titles, rosters, emoji uploads,
            // Git authors, notebook content or files. Use the same art as course covers.
            var art = await artwork.ResolveAsync("project", title, new NotebookCoverSource(excerpts, []), ct);
            art = art with { Direction = art.Direction +
                " Show what the student project does in one distinct scene. Use the description as the primary source and repository terms only as context." };
            if (!await projects.AnyAsync(p => p.Version == version && p.GitPaused == project.GitPaused, ct))
                return Conflict(new { error = "project_changed" });
            var bytes = await generator.GenerateAsync(title, excerpts, ct, art);
            if (!await projects.AnyAsync(p => p.Version == version && p.GitPaused == project.GitPaused, ct))
                return Conflict(new { error = "project_changed" });
            Response.Headers[SourceHeader] = source;
            Response.Headers.AccessControlExposeHeaders = SourceHeader;
            return File(bytes, "image/webp");
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.TooManyRequests)
        {
            return StatusCode(429, new { error = "image_generation_busy" });
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException
            || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            return StatusCode(502, new { error = "image_generation_failed" });
        }
    }

    private async Task<string> AddGitHubAsync(Guid projectId, Guid holdId, List<string> excerpts, CancellationToken ct)
    {
        var repo = await (from r in db.ProjectRepositories
            join org in ProjectGitService.Destinations(db) on r.BindingId equals org.Id
            where r.ProjectId == projectId && org.HoldId == holdId && r.IsPublic && r.Status == "ready" && r.RepositoryId > 0
            select new
            {
                r.RepositoryId, r.FullName, r.Url,
                Sha = r.ReadmeStatus == "synced" && r.PullRequestNumber == null && r.ReadmeSha != r.ReadmeBaselineSha
                    ? r.ReadmeSha : null
            }).SingleOrDefaultAsync(ct);
        if (repo?.RepositoryId is not long id || repo.FullName == null
            || !string.Equals(repo.Url, $"https://github.com/{repo.FullName}", StringComparison.OrdinalIgnoreCase)) return "none";

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            var (name, readme) = await github.PublicCoverSourceAsync(id, repo.FullName, repo.Sha, budget.Token);
            if (name == null) return "none";
            var topic = ProjectCoverSource.Excerpt(ProjectNames.PublicSubject(name, projectId) ?? name.Replace('-', ' ').Replace('_', ' '), 100);
            if (topic.Length > 0) excerpts.Add($"GitHub · {topic}");
            var prose = ProjectCoverSource.Excerpt(readme);
            if (prose.Length == 0) return topic.Length > 0 ? "repository" : "none";
            excerpts.Add($"README · {prose}");
            return "readme";
        }
        catch (Exception ex) when (ex is ClassroomGitHubException or IOException
            || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            // A missing, private or unavailable repo must not block a description-only preview.
            return "none";
        }
    }
}
