using System.Text.Json;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

public sealed partial class NotebooksController
{
    [HttpGet("projects/{projectId:guid}")]
    public async Task<IActionResult> ProjectNotebook(Guid projectId, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        var project = await (from p in new ProjectAccess(db).ReadableProjects(User)
            join n in db.Notebooks on (Guid?)p.Id equals n.ProjectId
            where p.Id == projectId
            select new { NotebookId = n.Id, p.HoldId, p.Title, p.Archived }).SingleOrDefaultAsync(ct);
        if (project is null) return NotFound();

        var pages = await access.ReadableDocuments(User).AsNoTracking()
            .Where(d => d.NotebookId == project.NotebookId)
            .OrderBy(d => d.ProjectMembershipId != null).ThenBy(d => d.ProjectMemberLeft)
            .ThenBy(d => d.Title).ThenBy(d => d.Id)
            .Select(d => new ProjectNotebookPage(d.Id, d.Title, d.ProjectMembershipId, d.ProjectMemberLeft,
                !d.ProjectMemberLeft && db.Memberships.Any(m => m.Id == d.ProjectMembershipId && m.UserSub == sub),
                d.UpdatedAtUtc, d.Revision, d.LastEditedByName)).ToArrayAsync(ct);
        var home = pages.SingleOrDefault(p => p.MembershipId == null);
        if (home is null) return NotFound();
        NoCache();
        return Ok(new ProjectNotebookInfo(project.NotebookId, projectId, project.HoldId, project.Title,
            await access.CanEditAsync(home.Id, User, ct), !project.Archived, project.Archived, pages));
    }

    [HttpGet("pages/{id:guid}/project-history")]
    public async Task<IActionResult> ProjectHistory(Guid id, CancellationToken ct, long? before = null)
    {
        if (!await CanReadHistory(id, ct)) return NotFound();
        var rows = await db.ProjectNotebookRevisions.AsNoTracking().Where(r => r.PageId == id
                && (before == null || r.Revision < before)).OrderByDescending(r => r.Revision).Take(20)
            .Select(r => new { r.Revision, r.SavedAtUtc, r.ContributorsJson }).ToArrayAsync(ct);
        NoCache();
        return Ok(rows.Select(r =>
        {
            var actors = JsonSerializer.Deserialize<ProjectNotebookContributor[]>(r.ContributorsJson) ?? [];
            return new ProjectNotebookChange(r.Revision, r.SavedAtUtc, actors.Select(c => c.Name).ToArray(),
                actors.FirstOrDefault()?.Activity);
        }).ToArray());
    }

    [HttpGet("pages/{id:guid}/project-history/{revision:long}")]
    public async Task<IActionResult> ProjectText(Guid id, long revision, CancellationToken ct)
    {
        if (!await CanReadHistory(id, ct)) return NotFound();
        var text = await db.ProjectNotebookRevisions.AsNoTracking()
            .Where(r => r.PageId == id && r.Revision == revision)
            .Select(r => new ProjectNotebookText(r.Revision, r.Text)).SingleOrDefaultAsync(ct);
        NoCache();
        return text is null ? NotFound() : Ok(text);
    }

    private Task<bool> CanReadHistory(Guid id, CancellationToken ct) =>
        access.ReadableDocuments(User).AnyAsync(d => d.Id == id && d.Notebook!.ProjectId != null, ct);
}
