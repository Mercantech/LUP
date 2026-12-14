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
                             select new { Repo = e.Workspace.RepositoryId, e.Workspace.GroupId, e.GitHubId, e.StartedAtUtc, a.Binding })
            .SingleOrDefaultAsync(ct);
        if (project is null) return NotFound();
        await VerifiedAccount(project.GitHubId, ct);
        var binding = project.GroupId is Guid groupId
            ? await (from r in db.ProjectRepositories join b in db.ClassroomBindings on r.BindingId equals b.Id
                     where r.ProjectId == groupId && r.RepositoryId == project.Repo && b.HoldId == project.Binding.HoldId
                     select b).SingleOrDefaultAsync(ct)
            : null;
        var text = await github.GetCvContributionAsync(Credential(binding ?? project.Binding), project.Repo!.Value,
            project.GitHubId, project.StartedAtUtc, ct);
        return Ok(new CvContributionSuggestion(text));
    }
}
