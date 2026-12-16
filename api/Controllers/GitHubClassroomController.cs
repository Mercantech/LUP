using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Classroom;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/github-classroom"), ClassroomErrors]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed partial class GitHubClassroomController(AppDbContext db, CourseAccess access, GitHubProfileSources profiles,
    GitHubClassroomClient github, IMemoryCache? activityCache = null) : ControllerBase
{
    private Guid Subject => UserClaims.GetSub(User) is Guid sub && sub != Guid.Empty ? sub : throw Failure(401, "Log ind igen.");
    private static ClassroomGitHubException Failure(int status, string error) => new(status, error);
    private static ClassroomGitHubOrganization Credential(ClassroomOrganizationBinding b) =>
        new(b.OrganizationId, b.Login, b.TeacherGitHubId, b.TeacherSub, b.ProtectedToken);
    private static string Slugify(string s) => Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

    private async Task<GitHubProfileSources.AuthGitHubAccount> VerifiedAccount(long id, CancellationToken ct)
    {
        var sub = Subject;
        if (id <= 0 || !await db.GitHubAccountProfiles.AsNoTracking().AnyAsync(p => p.UserSub == sub && p.GitHubId == id, ct))
            throw Failure(409, "Tilknyt og opdatér din GitHub-konto under Min profil.");
        if (!AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var bearer) ||
            !bearer.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(bearer.Parameter))
            throw Failure(401, "Log ind igen.");
        try
        {
            var links = await profiles.GetLinkedAccountsAsync(sub, bearer, ct);
            return links.TryGetValue(id, out var account) ? account : throw Failure(409, "GitHub-kontoen er ikke længere tilknyttet hos Auth.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw Failure(503, "Mercantec Auth kunne ikke bekræfte GitHub-kontoen. Prøv igen.");
        }
    }

    private Task<ClassroomOrganizationBinding?> OwnBinding(Guid holdId, Guid id, CancellationToken ct)
    {
        var teacher = Subject;
        return db.ClassroomBindings.SingleOrDefaultAsync(b => b.Id == id && b.HoldId == holdId && b.TeacherSub == teacher, ct);
    }

    [HttpGet("organizations")]
    public async Task<IActionResult> Organizations(Guid holdId, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        var teacher = Subject;
        return Ok(await db.ClassroomBindings.Where(b => b.HoldId == holdId && b.TeacherSub == teacher).OrderBy(b => b.Login)
            .Select(b => new GitHubClassroomOrganization(b.Id, b.Login, b.DisplayName, b.OrganizationId)).ToArrayAsync(ct));
    }

    [HttpPost("organizations")]
    public async Task<IActionResult> Bind(Guid holdId, BindClassroomOrganization body, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        await VerifiedAccount(body.GitHubId, ct);
        var verified = await github.BindOrganizationAsync(body.Organization, body.Token, body.GitHubId, Subject, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Hold.Where(h => h.Id == holdId).ExecuteUpdateAsync(s => s.SetProperty(h => h.Name, h => h.Name), ct);
        var sub = Subject;
        var binding = await db.ClassroomBindings.SingleOrDefaultAsync(b => b.HoldId == holdId && b.TeacherSub == sub && b.OrganizationId == verified.OrganizationId, ct);
        if (binding is null)
        {
            binding = new() { Id = Guid.NewGuid(), HoldId = holdId, TeacherSub = sub, OrganizationId = verified.OrganizationId };
            db.ClassroomBindings.Add(binding);
        }
        binding.TeacherGitHubId = verified.TeacherGitHubId;
        binding.Login = verified.Login;
        binding.ProtectedToken = verified.ProtectedToken;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(new GitHubClassroomOrganization(binding.Id, binding.Login, binding.DisplayName, binding.OrganizationId));
    }

    [HttpPatch("organizations/{id:guid}")]
    public async Task<IActionResult> RenameOrganization(Guid holdId, Guid id, RenameClassroomOrganization body, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct) || await OwnBinding(holdId, id, ct) is not { } binding) return NotFound();
        var name = body.DisplayName?.Trim();
        if (name is { Length: > 120 } || name?.Any(char.IsControl) == true) throw Failure(400, "Brug et visningsnavn på højst 120 tegn.");
        binding.DisplayName = string.IsNullOrEmpty(name) ? null : name;
        await db.SaveChangesAsync(ct);
        return Ok(new GitHubClassroomOrganization(binding.Id, binding.Login, binding.DisplayName, binding.OrganizationId));
    }

    [HttpDelete("organizations/{id:guid}")]
    public async Task<IActionResult> DeleteOrganization(Guid holdId, Guid id, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct) || await OwnBinding(holdId, id, ct) is not { } binding) return NotFound();
        if (await db.ClassroomAssignments.AnyAsync(a => a.BindingId == id, ct) ||
            await db.ProjectGitPolicies.AnyAsync(p => p.BindingId == id, ct) ||
            await db.ProjectRepositories.AnyAsync(r => r.BindingId == id, ct)) return Conflict(new { error = "Organisationen er i brug." });
        db.Remove(binding);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Conflict(new { error = "Organisationen er i brug." }); }
        return NoContent();
    }

    [HttpGet("templates")]
    public async Task<IActionResult> Templates(Guid holdId, Guid organizationId, CancellationToken ct, bool publicOnly = false)
    {
        if (!await access.CanManageAsync(holdId, User, ct) || await OwnBinding(holdId, organizationId, ct) is not { } binding) return NotFound();
        return Ok(await github.ListTemplatesAsync(Credential(binding), ct, publicOnly));
    }

    [HttpPut("quests/{id:guid}")]
    public async Task<IActionResult> Save(Guid id, SaveGitHubClassroomAssignment body, CancellationToken ct)
    {
        var quest = await db.LearningQuests.AsNoTracking().SingleOrDefaultAsync(q => q.Id == id, ct);
        if (quest is null || quest.ProjectRequirement != null || !await access.CanManageAsync(quest.HoldId, User, ct)) return NotFound();
        var binding = await OwnBinding(quest.HoldId, body.OrganizationId, ct);
        if (binding is null) return NotFound();
        if (body.MaxTeamSize is < 1 or > 100 || (body.Slug is not null && (body.Slug.Length > 60 || Slugify(body.Slug).Length == 0)))
            throw Failure(400, "Kontrollér gruppestørrelse og invitationslink.");
        var template = string.IsNullOrWhiteSpace(body.TemplateFullName) ? null : body.TemplateFullName.Trim();
        if (template is not null) await github.ValidateTemplateAsync(Credential(binding), template, ct, isPrivate: quest.SubmissionMode == "individual" && body.IsPrivate);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await QuestWriteLock.AcquireAsync(db, id, ct);
        quest = await db.LearningQuests.AsNoTracking().SingleAsync(q => q.Id == id, ct);
        if (body.AllowStudentGroups && (quest.SubmissionMode == "individual" || quest.GroupSetId != null || quest.AudienceMode == "groups"))
            throw Failure(400, "Elevoprettede grupper kræver gruppeaflevering uden et fast gruppesæt eller en gruppemålgruppe.");
        if (!await ClassroomRosterRules.BelongsToHoldAsync(db, quest.HoldId, body.RosterId, ct)) throw Failure(400, "Deltagerlisten tilhører et andet hold.");
        var a = await db.ClassroomAssignments.SingleOrDefaultAsync(x => x.QuestId == id, ct);
        if (a is null)
        {
            var prefix = Slugify(quest.Title);
            if (prefix.Length == 0) prefix = "opgave";
            var suffix = Guid.NewGuid().ToString("N")[..8];
            a = new() { QuestId = id, InviteToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(20)).ToLowerInvariant(),
                Slug = $"{prefix[..Math.Min(44, prefix.Length)]}-{suffix}" };
            db.ClassroomAssignments.Add(a);
        }
        if (a.BindingId != Guid.Empty && a.BindingId != binding.Id && await db.ClassroomWorkspaces.AnyAsync(w => w.QuestId == id, ct))
            throw Failure(409, "Organisationen er i brug af elevernes repositories.");
        if (body.Slug is not null) a.Slug = Slugify(body.Slug);
        if (a.Slug.Length == 40 && a.Slug.All(Uri.IsHexDigit)) throw Failure(400, "Vælg et andet invitationslink.");
        a.BindingId = binding.Id; a.Template = template; a.IsPrivate = quest.SubmissionMode != "group" && body.IsPrivate; a.RosterId = body.RosterId;
        a.EnforceRoster = body.EnforceRoster; a.MaxTeamSize = body.MaxTeamSize; a.AllowStudentGroups = body.AllowStudentGroups; a.Archived = body.Archived;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { throw Failure(409, "Invitationslinket er optaget, eller en anden har ændret opsætningen."); }
        await tx.CommitAsync(ct);
        return await Get(id, ct);
    }

    [HttpDelete("quests/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var hold = await db.ClassroomAssignments.Where(a => a.QuestId == id).Select(a => (Guid?)a.Quest.HoldId).SingleOrDefaultAsync(ct);
        if (hold is not Guid holdId || !await access.CanManageAsync(holdId, User, ct)) return NotFound();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await QuestWriteLock.AcquireAsync(db, id, ct);
        await db.ClassroomAssignments.Where(a => a.QuestId == id).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }
}

internal sealed class ClassroomErrorsAttribute : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        if (context.Exception is ClassroomGitHubException ex)
        {
            context.Result = new ObjectResult(new { error = ex.Message }) { StatusCode = ex.StatusCode };
            context.ExceptionHandled = true;
        }
    }
}
