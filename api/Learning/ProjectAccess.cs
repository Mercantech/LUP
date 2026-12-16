using System.Security.Claims;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Learning;

public sealed class ProjectAccess(AppDbContext db)
{
    public static IQueryable<GroupProject> Active(AppDbContext db) =>
        db.GroupProjects.Where(p => !p.Archived && !p.Hold.Archived && p.HoldId == p.Group.HoldId &&
            (p.Group.GroupSetId == null || db.LearningGroupSets.Any(s =>
                s.Id == p.Group.GroupSetId && s.HoldId == p.HoldId && !s.Archived)));

    public IQueryable<GroupProject> EditableProjects(ClaimsPrincipal user)
    {
        if (UserClaims.GetSub(user) is not Guid sub) return db.GroupProjects.Where(_ => false);
        return Active(db).Where(p => p.Group.Members.Any(m =>
            m.Membership.HoldId == p.HoldId && m.Membership.UserSub == sub));
    }

    public IQueryable<GroupProject> ManageableProjects(ClaimsPrincipal user)
    {
        var holds = new CourseAccess(db).AccessibleHolds(user, manageOnly: true);
        return Active(db).Where(p => holds.Any(h => h.Id == p.HoldId));
    }

    // A group member may submit their own work. A teacher manages only covers on their own holds.
    public IQueryable<GroupProject> CoverProjects(ClaimsPrincipal user) =>
        UserClaims.IsTeacher(user) ? ManageableProjects(user) : EditableProjects(user);

    public IQueryable<GroupProject> ReadableProjects(ClaimsPrincipal user)
    {
        if (UserClaims.GetSub(user) is not Guid sub) return db.GroupProjects.Where(_ => false);
        var holds = new CourseAccess(db).AccessibleHolds(user, manageOnly: true);
        return Active(db).Where(p => holds.Any(h => h.Id == p.HoldId) ||
            p.Group.Members.Any(m => m.Membership.HoldId == p.HoldId && m.Membership.UserSub == sub));
    }

    public Task<bool> CanReadAsync(Guid projectId, ClaimsPrincipal user, CancellationToken ct) =>
        ReadableProjects(user).AnyAsync(p => p.Id == projectId, ct);
    public Task<bool> CanEditAsync(Guid projectId, ClaimsPrincipal user, CancellationToken ct) =>
        EditableProjects(user).AnyAsync(p => p.Id == projectId, ct);
    public Task<bool> CanManageAsync(Guid projectId, ClaimsPrincipal user, CancellationToken ct) =>
        ManageableProjects(user).AnyAsync(p => p.Id == projectId, ct);
}
