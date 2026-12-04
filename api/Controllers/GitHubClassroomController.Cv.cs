using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

public sealed partial class GitHubClassroomController
{
    [HttpGet("workspaces/{id:guid}/cv-contribution")]
    public async Task<IActionResult> CvContribution(Guid id, CancellationToken ct)
    {
        var project = await (from e in OwnEnrollments()
                             join a in db.ClassroomAssignments on e.QuestId equals a.QuestId
                             where e.WorkspaceId == id && e.Status == "active" && e.Workspace.RepositoryId != null
                             select new { Repo = e.Workspace.RepositoryId, e.GitHubId, e.StartedAtUtc, a.Binding })
            .SingleOrDefaultAsync(ct);
        if (project is null) return NotFound();
        await VerifiedAccount(project.GitHubId, ct);
        var text = await github.GetCvContributionAsync(Credential(project.Binding), project.Repo!.Value,
            project.GitHubId, project.StartedAtUtc, ct);
        return Ok(new CvContributionSuggestion(text));
    }
}
