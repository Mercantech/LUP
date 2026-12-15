using System.Security.Cryptography;
using System.Text.Json;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/notion/holds/{holdId:guid}")]
public sealed class NotionGroupsController(AppDbContext db, CourseAccess access) : ControllerBase
{
    [HttpGet("members")]
    public async Task<IActionResult> Members(Guid holdId, CancellationToken ct)
    {
        if (!await access.CanAccessAsync(holdId, User, ct)) return NotFound();
        var groups = await AccessibleGroups(holdId, ct);
        var members = await db.Memberships.AsNoTracking().Where(m => m.HoldId == holdId)
            .OrderBy(m => m.DisplayName).Select(m => new { m.Id, m.DisplayName }).ToArrayAsync(ct);
        return Ok(members.Select(m => new NotionHoldMember(m.Id, m.DisplayName ?? "Elev",
            groups.Where(g => g.Members.Any(x => x.Id == m.Id)).Select(g => g.Id).ToArray())).ToArray());
    }

    [HttpGet("members/{membershipId:guid}")]
    public async Task<IActionResult> Member(Guid holdId, Guid membershipId, CancellationToken ct)
    {
        if (!await access.CanAccessAsync(holdId, User, ct)) return NotFound();
        var member = await db.Memberships.AsNoTracking().Where(m => m.Id == membershipId && m.HoldId == holdId)
            .Select(m => new { m.Id, m.DisplayName }).SingleOrDefaultAsync(ct);
        if (member is null) return NotFound();
        var groups = await AccessibleGroups(holdId, ct);
        return Ok(new NotionStudentProfile(member.Id, holdId, member.DisplayName ?? "Elev",
            groups.Where(g => g.Members.Any(m => m.Id == member.Id)).ToArray()));
    }

    [HttpGet("groups")]
    public async Task<IActionResult> Groups(Guid holdId, CancellationToken ct)
    {
        if (!await access.CanAccessAsync(holdId, User, ct)) return NotFound();
        return Ok(await AccessibleGroups(holdId, ct));
    }

    [HttpPost("groups")]
    public async Task<IActionResult> Create(Guid holdId, SaveNotionGroup request, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        if (!await ValidSet(holdId, request.GroupSetId, ct)) return BadRequest(new { error = "invalid_group_set" });
        var members = await ValidMembers(holdId, request, ct);
        if (members is null) return BadRequest(new { error = "invalid_group" });
        var group = new LearningGroup { Id = Guid.NewGuid(), HoldId = holdId, Name = request.Name?.Trim() ?? "", GroupSetId = request.GroupSetId };
        foreach (var member in members) group.Members.Add(new() { Membership = member, MembershipId = member.Id });
        if (request.RequestId == Guid.Empty) return BadRequest(new { error = "invalid_request_id" });
        var result = await GroupCreation.SaveAsync(db, group, request.RequestId, ct);
        return result is null ? Conflict(new { error = "batch_request_changed" }) : Ok(View(result));
    }

    [HttpPut("groups/{groupId:guid}")]
    public async Task<IActionResult> Update(Guid holdId, Guid groupId, SaveNotionGroup request, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        var group = await Query(holdId).SingleOrDefaultAsync(g => g.Id == groupId, ct);
        if (group is null) return NotFound();
        var setId = request.GroupSetId ?? group.GroupSetId;
        if (!await ValidSet(holdId, setId, ct)) return BadRequest(new { error = "invalid_group_set" });
        if (setId != group.GroupSetId && await db.QuestSubmissions.AnyAsync(s => s.GroupId == groupId, ct))
            return Conflict(new { error = "group_set_in_use" });
        var members = await ValidMembers(holdId, request, ct);
        if (members is null || string.IsNullOrWhiteSpace(request.Name)) return BadRequest(new { error = "invalid_group" });
        if (group.Version != request.Version) return Conflict(new { error = "group_changed" });
        group.Name = request.Name.Trim(); group.GroupSetId = setId; group.Version++;
        var wanted = members.Select(m => m.Id).ToHashSet();
        foreach (var old in group.Members.Where(m => !wanted.Contains(m.MembershipId)).ToArray()) db.LearningGroupMembers.Remove(old);
        foreach (var member in members.Where(m => !group.Members.Any(x => x.MembershipId == m.Id)))
            group.Members.Add(new() { Membership = member, MembershipId = member.Id });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { error = "group_changed" }); }
        return Ok(View(await Query(holdId).AsNoTracking().SingleAsync(g => g.Id == groupId, ct)));
    }

    [HttpDelete("groups/{groupId:guid}")]
    public async Task<IActionResult> Delete(Guid holdId, Guid groupId, [FromQuery] int version, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        var group = await db.LearningGroups.SingleOrDefaultAsync(g => g.HoldId == holdId && g.Id == groupId, ct);
        if (group is null) return NotFound();
        if (group.Version != version) return Conflict(new { error = "group_changed" });
        if (!await ValidSet(holdId, group.GroupSetId, ct)) return BadRequest(new { error = "invalid_group_set" });
        if (await db.QuestSubmissions.AnyAsync(s => s.GroupId == groupId, ct))
            return Conflict(new { error = "group_has_submissions" });
        if (await db.QuestAudienceGroups.AnyAsync(a => a.GroupId == groupId, ct))
            return Conflict(new { error = "group_is_quest_audience" });
        if (await db.ClassroomWorkspaces.AnyAsync(w => w.GroupId == groupId, ct))
            return Conflict(new { error = "group_has_workspace" });

        var pages = db.NotebookDocuments.Where(p => p.Notebook!.ProjectId == groupId);
        if (await db.ProjectMediaReceipts.AnyAsync(x => x.ProjectId == groupId, ct) ||
            await db.ProjectRepositories.AnyAsync(x => x.ProjectId == groupId, ct) ||
            await db.GroupProjects.AnyAsync(x => x.Id == groupId && (x.Version > 0 || x.Description != ""), ct) ||
            await pages.AnyAsync(p => p.Revision > 0 || p.Kind != "project" && p.Kind != "project-member" ||
                db.NotebookComments.Any(c => c.PageId == p.Id) || db.NotebookAssets.Any(a => a.DocumentId == p.Id), ct))
            return Conflict(new { error = "group_has_project_content" });

        db.LearningGroups.Remove(group);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { error = "group_changed" }); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        { return Conflict(new { error = "group_in_use" }); }
        return NoContent();
    }

    [HttpPost("groups/batch")]
    public async Task<IActionResult> CreateBatch(Guid holdId, SaveNotionGroupBatch request, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        if (request.RequestId == Guid.Empty || request.Groups is null || request.Groups.Length is < 1 or > 100
            || request.Groups.Any(g => g is null || !ValidShape(g))
            || request.Groups.Any(g => g.GroupSetId is not null && g.GroupSetId != request.GroupSetId)
            || request.Groups.Where(g => !string.IsNullOrWhiteSpace(g.Name))
                .GroupBy(g => g.Name!.Trim(), StringComparer.OrdinalIgnoreCase).Any(names => names.Count() > 1))
            return BadRequest(new { error = "invalid_group_batch" });

        var ids = request.Groups.SelectMany(g => g.MembershipIds).ToArray();
        // A roulette round assigns each pupil once; membership in older rounds is preserved.
        if (ids.Length > 250 || ids.Distinct().Count() != ids.Length)
            return BadRequest(new { error = "invalid_group_batch" });
        var fingerprint = BatchFingerprint(holdId, request);
        if (request.RequestId is Guid requestId)
        {
            var replay = await FindBatch(holdId, requestId, ct);
            if (replay.Length > 0) return ReplayBatch(replay, fingerprint, request.Groups.Length);
        }
        if (!await ValidSet(holdId, request.GroupSetId, ct)) return BadRequest(new { error = "invalid_group_set" });
        var members = await db.Memberships.Where(m => m.HoldId == holdId && ids.Contains(m.Id)).ToDictionaryAsync(m => m.Id, ct);
        if (members.Count != ids.Length) return BadRequest(new { error = "invalid_group_batch" });
        var groups = request.Groups.Select((draft, ordinal) =>
        {
            var group = new LearningGroup { Id = Guid.NewGuid(), HoldId = holdId, Name = draft.Name?.Trim() ?? "", GroupSetId = request.GroupSetId,
                BatchRequestId = request.RequestId, BatchOrdinal = request.RequestId is null ? null : ordinal,
                BatchFingerprint = request.RequestId is null ? null : fingerprint };
            foreach (var id in draft.MembershipIds) group.Members.Add(new() { MembershipId = id, Membership = members[id] });
            return group;
        }).ToArray();
        db.LearningGroups.AddRange(groups);
        // One SaveChanges transaction stores the complete preview or none of it.
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) when (request.RequestId is not null)
        {
            // A competing request may have saved this round while our request was in flight.
            db.ChangeTracker.Clear();
            var replay = await FindBatch(holdId, request.RequestId.Value, ct);
            if (replay.Length == 0) throw;
            return ReplayBatch(replay, fingerprint, request.Groups.Length);
        }
        return Ok(groups.Select(View).ToArray());
    }

    private Task<LearningGroup[]> FindBatch(Guid holdId, Guid requestId, CancellationToken ct) =>
        Query(holdId).AsNoTracking().Where(g => g.BatchRequestId == requestId).OrderBy(g => g.BatchOrdinal).ToArrayAsync(ct);
    private IActionResult ReplayBatch(LearningGroup[] groups, string fingerprint, int count) =>
        groups.Length == count && groups.All(g => g.BatchFingerprint == fingerprint)
            ? Ok(groups.Select(View).ToArray()) : Conflict(new { error = "batch_request_changed" });
    private static string BatchFingerprint(Guid holdId, SaveNotionGroupBatch request) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            HoldId = holdId, request.GroupSetId,
            Groups = request.Groups.Select(g => new { Name = g.Name?.Trim() ?? "", MembershipIds = g.MembershipIds.Order().ToArray() }).ToArray()
        })));

    private async Task<NotionGroupView[]> AccessibleGroups(Guid holdId, CancellationToken ct)
    {
        var sub = UserClaims.GetSub(User);
        var manage = await access.CanManageAsync(holdId, User, ct);
        var groups = await Query(holdId).AsNoTracking()
            .Where(g => manage || g.Members.Any(m => m.Membership.UserSub == sub)).ToListAsync(ct);
        var active = await ProjectAccess.Active(db).Where(p => p.HoldId == holdId).Select(p => p.Id).ToHashSetAsync(ct);
        return groups.OrderBy(g => g.Name).Select(g => View(g) with { HasProject = active.Contains(g.Id) }).ToArray();
    }

    private IQueryable<LearningGroup> Query(Guid holdId) => db.LearningGroups.Where(g => g.HoldId == holdId)
        .Include(g => g.Members).ThenInclude(m => m.Membership);
    private Task<bool> ValidSet(Guid holdId, Guid? id, CancellationToken ct) => id is null ? Task.FromResult(true)
        : db.LearningGroupSets.AnyAsync(s => s.Id == id && s.HoldId == holdId && !s.Archived, ct);
    private async Task<List<Membership>?> ValidMembers(Guid holdId, SaveNotionGroup request, CancellationToken ct)
    {
        if (!ValidShape(request)) return null;
        var members = await db.Memberships.Where(m => m.HoldId == holdId && request.MembershipIds.Contains(m.Id)).ToListAsync(ct);
        return members.Count == request.MembershipIds.Length ? members : null;
    }
    private static bool ValidShape(SaveNotionGroup request) =>
        request.Name is not { Length: > 120 } && request.Name?.Any(char.IsControl) != true
        && request.MembershipIds is not null && request.MembershipIds.Length is >= 1 and <= 250
        && request.MembershipIds.Distinct().Count() == request.MembershipIds.Length;
    private static NotionGroupView View(LearningGroup group) => new(group.Id, group.HoldId, group.Name, group.Version,
        group.Members.Where(m => m.Membership is not null).OrderBy(m => m.Membership.DisplayName)
            .Select(m => new NotionMember(m.MembershipId, m.Membership.DisplayName ?? "Elev")).ToArray(), group.GroupSetId);
}
