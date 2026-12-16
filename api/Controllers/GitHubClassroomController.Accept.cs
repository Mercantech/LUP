using System.Security.Claims;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Classroom;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

public sealed partial class GitHubClassroomController
{
    [HttpPost("quests/{id:guid}/accept")]
    public Task<IActionResult> Accept(Guid id, AcceptGitHubClassroomAssignment body, CancellationToken ct) =>
        Start(id, body.GitHubId, body.GroupId, null, false, ct);

    [HttpPost("quests/{id:guid}/groups")]
    public Task<IActionResult> CreateGroup(Guid id, CreateGitHubClassroomGroup body, CancellationToken ct) =>
        Start(id, body.GitHubId, null, body.Name ?? "", false, ct);

    [HttpPost("quests/{id:guid}/groups/{groupId:guid}/join")]
    public Task<IActionResult> JoinGroup(Guid id, Guid groupId, AcceptGitHubClassroomAssignment body, CancellationToken ct) =>
        Start(id, body.GitHubId, groupId, null, true, ct);

    private async Task<IActionResult> Start(Guid id, long githubId, Guid? groupId, string? newGroup, bool join, CancellationToken ct)
    {
        var sub = Subject;
        if (UserClaims.IsTeacher(User)) return Forbid();
        Guid enrollmentId;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await QuestWriteLock.AcquireAsync(db, id, ct);
            var a = await db.ClassroomAssignments.Include(x => x.Quest).Include(x => x.Binding).SingleOrDefaultAsync(x => x.QuestId == id, ct);
            if (a is null || a.Archived || a.Quest.ProjectRequirement != null || !await new QuestAudienceAccess(db).AssignedTo(db.LearningQuests.Where(q => q.Id == id), sub).AnyAsync(ct)) return NotFound();
            var account = await VerifiedAccount(githubId, ct);
            await VerifyRoster(a, githubId, ct);
            var enrollment = await db.ClassroomEnrollments.Include(e => e.Workspace)
                .SingleOrDefaultAsync(e => e.QuestId == id && e.UserSub == sub, ct);
            // An enrollment is the current destination, not the history. Moving it never moves
            // the old workspace, submissions, participant snapshots or project-specific grants.
            var transfer = enrollment?.Workspace.GroupId is Guid previous && groupId is Guid target &&
                previous != target && newGroup == null &&
                await CanTransferAsync(a.Quest.HoldId, sub, previous, target, ct);
            if (enrollment is not null && !transfer)
            {
                // Replaying group creation must resolve to the original group, even after a lost HTTP response.
                if (newGroup is not null && enrollment.Workspace.StudentCreated && enrollment.Workspace.CreatedBySub == sub)
                    groupId = enrollment.Workspace.GroupId;
                if (enrollment.Workspace.GroupId != groupId)
                    throw Failure(409, "Du har allerede valgt en anden konto eller gruppe til opgaven.");
            }
            else if (enrollment is null && (newGroup is not null || join))
            {
                groupId = await SelectStudentGroup(a, sub, groupId, newGroup, ct);
            }
            await CheckParticipation(a, sub, groupId, ct);
            // Check the verified project account before reserving an enrollment. Old failed
            // reservations may be repaired only to that account, never after acceptance.
            var projectAccount = groupId is Guid projectId
                ? await db.ProjectGitGrants.Where(g => g.ProjectId == projectId && g.UserSub == sub)
                    .Select(g => (long?)g.GitHubId).SingleOrDefaultAsync(ct)
                : null;
            if (projectAccount.HasValue && projectAccount != githubId)
                throw Failure(409, "Brug samme GitHub-konto som på projektet.");
            var changeAccount = enrollment != null && !transfer && enrollment.GitHubId != githubId;
            if (changeAccount && (enrollment is not { Status: "failed", AcceptedAtUtc: null } || projectAccount != githubId))
                throw Failure(409, "Du har allerede valgt en anden konto eller gruppe til opgaven.");
            if (enrollment is null || transfer || changeAccount)
            {
                var owner = groupId is Guid g ? $"g:{g:N}" : $"u:{sub:N}";
                var w = await db.ClassroomWorkspaces.SingleOrDefaultAsync(x => x.QuestId == id && x.OwnerKey == owner, ct);
                if (w is null)
                {
                    var label = groupId is Guid group ? await db.LearningGroups.Where(x => x.Id == group).Select(x => x.Name).SingleAsync(ct) : account.Login ?? githubId.ToString();
                    var key = Guid.NewGuid();
                    var prefix = Slugify($"{a.Slug}-{label}");
                    w = new() { Id = key, QuestId = id, GroupId = groupId, OwnerKey = owner, CreatedBySub = sub,
                        StudentCreated = newGroup is not null, RepositoryName = $"{prefix[..Math.Min(72, prefix.Length)]}-{key.ToString("N")[..12]}",
                        Template = a.Template, IsPrivate = a.IsPrivate, CreatedAtUtc = DateTimeOffset.UtcNow };
                    db.ClassroomWorkspaces.Add(w);
                }
                if (enrollment == null)
                {
                    enrollment = new() { Id = Guid.NewGuid(), UserSub = sub, QuestId = id };
                    db.ClassroomEnrollments.Add(enrollment);
                }
                enrollment.Workspace = w;
                enrollment.WorkspaceId = w.Id;
                enrollment.GitHubId = githubId;
                enrollment.StartedAtUtc = DateTimeOffset.UtcNow;
                enrollment.AcceptedAtUtc = null;
                enrollment.Error = null;
                enrollment.Status = "pending";
                await db.SaveChangesAsync(ct);
            }
            enrollmentId = enrollment.Id;
            await tx.CommitAsync(ct);
        }
        db.ChangeTracker.Clear();
        return await Provision(id, enrollmentId, reopen: false, ct);
    }

    private async Task<bool> CanTransferAsync(Guid holdId, Guid sub, Guid previous, Guid target, CancellationToken ct)
    {
        // Serialize with teacher group edits. Never use a retry, an individual assignment,
        // or a request to join an unrelated group as permission to leave an active team.
        foreach (var id in new[] { previous, target }.Order())
        {
            var locked = await db.LearningGroups.Where(g => g.Id == id && g.HoldId == holdId)
                .ExecuteUpdateAsync(set => set.SetProperty(g => g.Name, g => g.Name), ct);
            if (locked != 1) return false;
        }
        var memberships = db.LearningGroupMembers.Where(m => m.Membership.HoldId == holdId && m.Membership.UserSub == sub);
        return !await memberships.AnyAsync(m => m.GroupId == previous, ct) &&
            await memberships.AnyAsync(m => m.GroupId == target, ct) &&
            await ProjectAccess.Active(db).AnyAsync(p => p.Id == target && p.HoldId == holdId && !p.GitPaused, ct);
    }

    private async Task VerifyRoster(ClassroomAssignment a, long githubId, CancellationToken ct)
    {
        if (!a.EnforceRoster || a.RosterId is null) return;
        var email = User.FindFirstValue("email");
        if (await ClassroomRosterRules.AllowsAsync(db, a.Quest.HoldId, a.RosterId, email, null, ct)) return;
        // A GitHub handle can be reassigned. Resolve the fresh Auth-confirmed ID before matching a roster handle.
        var login = await github.GetLoginAsync(Credential(a.Binding), githubId, ct);
        if (!await ClassroomRosterRules.AllowsAsync(db, a.Quest.HoldId, a.RosterId, email, login, ct))
            throw Failure(403, "Du står ikke på opgavens deltagerliste.");
    }

    private async Task CheckParticipation(ClassroomAssignment a, Guid sub, Guid? groupId, CancellationToken ct)
    {
        if (a.Archived || a.Quest.ProjectRequirement != null || !await new QuestAudienceAccess(db).CanParticipateAsync(a.Quest, sub, groupId, ct))
            throw Failure(403, "Du kan ikke deltage i opgaven med denne gruppe.");
        if (groupId is Guid gid)
        {
            var group = await db.LearningGroups.Where(g => g.Id == gid).Select(g => new { g.GroupSetId, Count = g.Members.Count }).SingleAsync(ct);
            if (group.GroupSetId is Guid set && await db.LearningGroupSets.AnyAsync(s => s.Id == set && s.Archived, ct))
                throw Failure(409, "Gruppesættet er arkiveret.");
            if (a.MaxTeamSize is int max && group.Count > max) throw Failure(409, "Gruppen er større end opgavens grænse.");
        }
    }

    private async Task<Guid> SelectStudentGroup(ClassroomAssignment a, Guid sub, Guid? groupId, string? name, CancellationToken ct)
    {
        var q = a.Quest;
        if (!a.AllowStudentGroups || q.GroupSetId != null || q.SubmissionMode == "individual" || q.AudienceMode == "groups")
            throw Failure(403, "Underviseren bestemmer grupperne til denne opgave.");
        var membership = await db.Memberships.SingleAsync(m => m.HoldId == q.HoldId && m.UserSub == sub, ct);
        if (a.StudentGroupSetId is null)
        {
            var set = new LearningGroupSet { Id = Guid.NewGuid(), HoldId = q.HoldId, Name = q.Title[..Math.Min(q.Title.Length, 120)] };
            db.LearningGroupSets.Add(set);
            a.StudentGroupSetId = set.Id;
            await db.SaveChangesAsync(ct);
        }
        if (!await db.LearningGroupSets.AnyAsync(s => s.Id == a.StudentGroupSetId && !s.Archived, ct))
            throw Failure(409, "Gruppesættet er arkiveret.");
        LearningGroup group;
        if (name is not null)
        {
            name = name.Trim();
            if (name.Length > 120 || name.Any(char.IsControl)) throw Failure(400, "Skriv et gruppenavn på højst 120 tegn.");
            if (name.Length > 0 && await db.LearningGroups.AnyAsync(g => g.GroupSetId == a.StudentGroupSetId && g.Name.ToLower() == name.ToLower(), ct))
                throw Failure(409, "Gruppenavnet er i brug.");
            group = new() { Id = Guid.NewGuid(), Name = name, HoldId = q.HoldId, GroupSetId = a.StudentGroupSetId };
            db.LearningGroups.Add(group);
        }
        else
        {
            if (!await db.ClassroomWorkspaces.AnyAsync(w => w.QuestId == q.Id && w.GroupId == groupId && w.StudentCreated, ct))
                throw Failure(404, "Gruppen findes ikke på denne opgave.");
            await db.LearningGroups.Where(g => g.Id == groupId).ExecuteUpdateAsync(s => s.SetProperty(g => g.Version, g => g.Version + 1), ct);
            group = await db.LearningGroups.Include(g => g.Members)
                .SingleOrDefaultAsync(g => g.Id == groupId && g.HoldId == q.HoldId && g.GroupSetId == a.StudentGroupSetId, ct)
                ?? throw Failure(404, "Gruppen er flyttet.");
            if (group.Members.Any(m => m.MembershipId == membership.Id)) return group.Id;
            if (a.MaxTeamSize is int max && group.Members.Count >= max) throw Failure(409, "Gruppen er fuld.");
            if (await db.QuestAudienceGroups.AnyAsync(x => x.GroupId == group.Id && x.QuestId != q.Id, ct) ||
                await db.QuestSubmissions.AnyAsync(x => x.GroupId == group.Id && x.QuestId != q.Id, ct) ||
                await db.ClassroomWorkspaces.AnyAsync(x => x.GroupId == group.Id && x.QuestId != q.Id, ct))
                throw Failure(409, "Gruppen bruges på andre opgaver. Bed din underviser om at tilføje dig.");
        }
        group.Members.Add(new LearningGroupMember { MembershipId = membership.Id });
        await db.SaveChangesAsync(ct);
        return group.Id;
    }
}
