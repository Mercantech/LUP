using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Classroom;

internal static class ClassroomEnrollments
{
    internal static IQueryable<ClassroomEnrollment> ForStudent(AppDbContext db, Guid sub)
    {
        var assigned = new QuestAudienceAccess(db).AssignedTo(db.LearningQuests, sub);
        return db.ClassroomEnrollments.AsNoTracking().Include(e => e.Workspace).Where(e => e.UserSub == sub &&
            assigned.Any(q => q.Id == e.QuestId &&
                (e.Workspace.GroupId == null && q.SubmissionMode != "group" ||
                 e.Workspace.Group != null && q.SubmissionMode != "individual" && e.Workspace.Group.HoldId == q.HoldId &&
                 (q.GroupSetId == null || e.Workspace.Group.GroupSetId == q.GroupSetId) &&
                 e.Workspace.Group.Members.Any(m => m.Membership.UserSub == sub && m.Membership.HoldId == q.HoldId) &&
                 (q.AudienceMode != "groups" || db.QuestAudienceGroups.Any(g => g.QuestId == q.Id && g.GroupId == e.Workspace.GroupId)))));
    }
}
