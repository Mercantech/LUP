using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

public sealed partial class GitHubClassroomController
{
    [HttpGet("teacher/holds")]
    public async Task<IActionResult> TeacherHolds(CancellationToken ct)
    {
        if (!UserClaims.IsTeacher(User)) return Forbid();
        var holds = access.AccessibleHolds(User, manageOnly: true).AsNoTracking();
        var assignments = db.ClassroomAssignments.AsNoTracking();
        var work = from w in db.ClassroomWorkspaces
                   join a in assignments on w.QuestId equals a.QuestId
                   select new { a.Quest.HoldId, w.RepositoryId };
        var students = from e in db.ClassroomEnrollments
                       join a in assignments on e.QuestId equals a.QuestId
                       select new { a.Quest.HoldId, e.Status, e.UserSub };
        var result = await holds.Where(h => assignments.Any(a => a.Quest.HoldId == h.Id)
                || db.ClassroomBindings.Any(b => b.HoldId == h.Id))
            .OrderBy(h => h.Name).ThenBy(h => h.Id)
            .Select(h => new ClassroomHoldSummary(h.Id, h.Name, assignments.Count(a => a.Quest.HoldId == h.Id),
                work.Count(w => w.HoldId == h.Id && w.RepositoryId != null),
                students.Where(e => e.HoldId == h.Id && e.Status == "active").Select(e => e.UserSub).Distinct().Count(),
                students.Count(e => e.HoldId == h.Id && e.Status == "failed"))).ToArrayAsync(ct);
        return Ok(result);
    }
}
