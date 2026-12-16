using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Learning;

internal sealed record ProjectSubmissionRule(ProjectVideoRule Rule, string? GitHubCommitUrl, string? GitHubCaptureStatus);

internal sealed class ProjectVideoRules(AppDbContext db)
{
    internal IQueryable<LearningQuest> Candidates(Guid holdId, Guid projectId)
    {
        var projects = ProjectAccess.Active(db);
        return db.LearningQuests.AsNoTracking().Where(q => q.HoldId == holdId && q.ProjectRequirement == null && q.ProjectVideo && q.Published
            && q.SubmissionMode == "group" && !db.ProjectHoldSettings.Any(s => s.HoldId == holdId && s.AutomationPaused)
            && projects.Any(p => p.Id == projectId && p.HoldId == holdId && !p.Archived)
            && !db.TeachingCourseResources.Any(r => r.Kind == "quest" && r.ResourceId == q.Id &&
                (r.Course.HoldId != holdId || r.Course.Archived || !r.Course.Published ||
                    !db.GroupProjectCourses.Any(pc => pc.ProjectId == projectId && pc.CourseId == r.CourseId)))
            && db.LearningGroups.Any(g => g.HoldId == holdId && g.Id == projectId &&
                (q.GroupSetId == null || g.GroupSetId == q.GroupSetId) &&
                (g.GroupSetId == null || db.LearningGroupSets.Any(s => s.Id == g.GroupSetId && s.HoldId == holdId && !s.Archived))));
    }

    // The same scope filter powers the teacher preview and the upload picker.
    // Recheck with QuestAudienceAccess under the row lock at receipt time.
    internal IQueryable<LearningQuest> ForGroup(Guid holdId, Guid projectId) =>
        Candidates(holdId, projectId).Where(q =>
            db.LearningGroupMembers.Any(m => m.GroupId == projectId)
            && !db.LearningGroupMembers.Any(m => m.GroupId == projectId && m.Membership.HoldId != holdId)
            && (q.AudienceMode == "hold"
                || q.AudienceMode == "groups" && db.QuestAudienceGroups.Any(a => a.QuestId == q.Id && a.GroupId == projectId)
                || q.AudienceMode == "students" && !db.LearningGroupMembers.Any(m => m.GroupId == projectId &&
                    !db.QuestAudienceMemberships.Any(a => a.QuestId == q.Id && a.MembershipId == m.MembershipId))));

    internal IQueryable<ProjectVideoRule> View(IQueryable<LearningQuest> quests) =>
        quests.OrderBy(q => q.Title).ThenBy(q => q.Id).Select(q => new ProjectVideoRule(q.Id, q.Title, q.DeadlineUtc,
            q.RewardXp, q.RewardGold, q.GroupSetId,
            db.TeachingCourseResources.Where(r => r.Kind == "quest" && r.ResourceId == q.Id && r.Course.HoldId == q.HoldId)
                .Select(r => (Guid?)r.CourseId).SingleOrDefault(),
            db.TeachingCourseResources.Where(r => r.Kind == "quest" && r.ResourceId == q.Id && r.Course.HoldId == q.HoldId)
                .Select(r => r.Course.Title).SingleOrDefault(),
            q.AudienceMode, q.Published, q.ProjectVideo));
}
