using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Integrations.GitHub;

public sealed partial class ProjectGitService
{
    internal async Task<ProjectRepository?> SyncAsync(Guid id, Guid? sub, long? verifiedAccount, CancellationToken ct)
    {
        var repo = await db.ProjectRepositories.SingleOrDefaultAsync(r => r.ProjectId == id, ct);
        if (repo == null) return null;
        await db.Entry(repo).ReloadAsync(ct);
        var now = DateTimeOffset.UtcNow;
        if (repo.Status == "provisioning" && repo.CheckedUtc > now.AddMinutes(-5)) return repo;
        repo.Status = "provisioning";
        repo.CheckedUtc = now;
        repo.Error = null;
        repo.Version++;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ClassroomGitHubException(409, "GitHub opdateres allerede. Prøv igen om lidt."); }

        var binding = await db.ClassroomBindings.AsNoTracking().SingleAsync(b => b.Id == repo.BindingId, ct);
        var org = Credential(binding);
        var holdId = await ProjectAccess.Active(db).Where(p => p.Id == id && !p.GitPaused).Select(p => (Guid?)p.HoldId).SingleOrDefaultAsync(ct);
        var active = holdId.HasValue;
        try
        {
            // Remove stale memberships first, even when the repo itself has been moved or archived.
            var grants = await db.ProjectGitGrants.Where(g => g.ProjectId == id).ToListAsync(ct);
            var activeSubs = await db.LearningGroupMembers.Where(m => m.GroupId == id && m.Group.HoldId == m.Membership.HoldId)
                .Select(m => m.Membership.UserSub).ToArrayAsync(ct);
            foreach (var grant in grants)
            {
                if (active && activeSubs.Contains(grant.UserSub) &&
                    await db.GitHubAccountProfiles.AnyAsync(p => p.UserSub == grant.UserSub && p.GitHubId == grant.GitHubId, ct)) continue;
                if (repo.TeamId is long team) await github.RevokeProjectGrantAsync(org, team, grant.GitHubId, ct);
                await db.ClassroomEnrollments.Where(e => e.Workspace.GroupId == id &&
                        e.Workspace.RepositoryId == repo.RepositoryId && e.UserSub == grant.UserSub &&
                        e.GitHubId == grant.GitHubId && e.Status == "active")
                    .ExecuteUpdateAsync(set => set.SetProperty(e => e.Status, "pending"), ct);
                db.ProjectGitGrants.Remove(grant);
                await db.SaveChangesAsync(ct);
            }
            if (!active) repo.Status = "archived";
            else if (repo.RepositoryId == null && (await db.ProjectHoldSettings.AnyAsync(h => h.HoldId == holdId && h.AutomationPaused, ct) ||
                     await db.ProjectGitPolicies.AnyAsync(p => p.HoldId == holdId && p.Paused, ct)))
                repo.Status = "pending";
            else
            {
                if (repo.RepositoryId == null)
                {
                    RequireDestination(binding);
                    if (binding.HoldId != holdId) throw new ClassroomGitHubException(409, "Forbindelsen tilhører et andet hold.");
                }
                // A pre-upgrade attempt might already have succeeded on GitHub under the original name.
                var name = repo.ProvisionName ?? $"lup-projekt-{id:N}";
                var remote = await github.ProvisionRepositoryAsync(org, name, repo.Template, !repo.IsPublic, id, repo.RepositoryId, ct);
                repo.RepositoryId = remote.Id;
                repo.FullName = remote.FullName;
                repo.Url = remote.HtmlUrl;
                if (repo.PullRequestNumber is int number) repo.PullRequestUrl = $"{remote.HtmlUrl}/pull/{number}";
                await db.SaveChangesAsync(ct);
                // Match both stable keys. Unrelated or historical workspaces keep their original destination.
                await db.ClassroomWorkspaces.Where(w => w.GroupId == id && w.RepositoryId == remote.Id &&
                        (w.FullName != remote.FullName || w.Url != remote.HtmlUrl))
                    .ExecuteUpdateAsync(set => set.SetProperty(w => w.FullName, remote.FullName)
                        .SetProperty(w => w.Url, remote.HtmlUrl), ct);
                repo.TeamId ??= await github.EnsureTeamAsync(org, name, id, ct);
                await db.SaveChangesAsync(ct);
                if (sub is Guid user && verifiedAccount is long account && activeSubs.Contains(user))
                {
                    if (!await db.LearningGroupMembers.AnyAsync(m => m.GroupId == id && m.Membership.UserSub == user, ct) ||
                        !await ProjectAccess.Active(db).AnyAsync(p => p.Id == id, ct))
                        throw new ClassroomGitHubException(403, "Du er ikke længere medlem af projektet.");
                    var grant = await db.ProjectGitGrants.SingleOrDefaultAsync(g => g.ProjectId == id && g.UserSub == user, ct);
                    if (grant != null && grant.GitHubId != account)
                        await github.RevokeProjectGrantAsync(org, repo.TeamId.Value, grant.GitHubId, ct);
                    if (grant == null)
                    {
                        grant = new() { ProjectId = id, UserSub = user };
                        db.ProjectGitGrants.Add(grant);
                    }
                    // Record the verified target before the remote write, also on an interrupted request.
                    grant.GitHubId = account;
                    grant.Status = "pending";
                    await db.SaveChangesAsync(ct);
                    await github.GrantTeamAccessAsync(org, repo.TeamId.Value, remote.Id, account, false, ct);
                    grant.Status = await github.TeamAccessActiveAsync(org, repo.TeamId.Value, account, ct) ? "active" : "invited";
                }
                repo.Status = "ready";
            }
        }
        catch (ClassroomGitHubException ex)
        {
            repo.Status = ex.StatusCode == 403 ? "access" : "error";
            repo.Error = ex.Message;
            if (ex.RepositoryBecamePrivate && repo.RepositoryId is long existingId)
            {
                repo.IsPublic = false;
                var linked = await db.ClassroomWorkspaces.Where(w => w.GroupId == id && w.RepositoryId == existingId)
                    .ToListAsync(ct);
                foreach (var workspace in linked) workspace.IsPrivate = true;
            }
        }
        repo.CheckedUtc = DateTimeOffset.UtcNow;
        repo.Version++;
        await db.SaveChangesAsync(ct);
        if (repo.Status == "ready" && repo.ReadmeStatus == "pending")
            await SyncReadmeAsync(id, null, null, ct);
        return repo;
    }

    // A GitHub proposal can be merged, squashed or replayed after the teacher signs out.
    // Hash the actual content, not the submitter of a later sync or a public commit's author.
    private static string ContentHash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n").Trim())));

    internal async Task<ProjectReadme> SyncReadmeAsync(Guid id, SaveProjectReadme? edit, Guid? editor, CancellationToken ct,
        ClaimsPrincipal? user = null)
    {
        var repo = await db.ProjectRepositories.SingleOrDefaultAsync(r => r.ProjectId == id, ct);
        if (repo?.RepositoryId is not long repositoryId) throw new ClassroomGitHubException(409, "Projektets repository er endnu ikke klar.");
        if (repo.Status == "provisioning") throw new ClassroomGitHubException(409, "GitHub opdateres. Prøv igen om lidt.");
        var org = Credential(await db.ClassroomBindings.AsNoTracking().SingleAsync(b => b.Id == repo.BindingId, ct));
        var teacher = user != null && UserClaims.IsTeacher(user);
        var author = !teacher && !repo.IsPublic && editor.HasValue
            ? await db.ProfileNames.Where(p => p.UserSub == editor).Select(p => p.DisplayName).SingleOrDefaultAsync(ct)
                ?? await db.LearningGroupMembers.Where(m => m.GroupId == id && m.Membership.UserSub == editor)
                    .Select(m => m.Membership.DisplayName).FirstOrDefaultAsync(ct) ?? "Underviser"
            : "";
        ProjectGitIntervention? intervention = null;
        async Task BeforeWrite()
        {
            if (user == null) return;
            if (editor is not Guid sub || sub != UserClaims.GetSub(user) ||
                !await WritableProjects(user).AnyAsync(p => p.Id == id, ct))
                throw new ClassroomGitHubException(403, "Du har ikke længere adgang til at ændre projektet.");
            if (!teacher) return;
            // Commit attribution before sending anything. A lost HTTP response or a racing
            // background refresh must never turn a teacher's change into a pupil submission.
            intervention = new()
            {
                Id = Guid.NewGuid(), ProjectId = id, TeacherSub = sub, RequestedUtc = DateTimeOffset.UtcNow,
                Action = edit!.PullRequest ? "proposal" : "readme", ContentHash = ContentHash(edit.Text)
            };
            db.ProjectGitInterventions.Add(intervention);
            await db.SaveChangesAsync(ct);
        }

        var previousSha = repo.ReadmeSha;
        ProjectReadme result;
        try
        {
            result = await github.ReadmeAsync(org, repositoryId, author, edit, repo.PullRequestNumber, ct, repo.IsPublic, BeforeWrite);
            var pullNumber = int.TryParse(result.PullRequestUrl?.Split('/').Last(), out var number) ? number : (int?)null;
            if (intervention != null)
            {
                if (result.Status == "blocked") intervention.ContentHash = null;
                if (result.Status == "synced" && result.Text == edit!.Text ||
                    result.Status == "approval" && edit!.PullRequest)
                {
                    intervention.ConfirmedUtc = result.CheckedUtc;
                    intervention.PullRequestNumber = pullNumber;
                }
            }
            var activity = db.ProjectGitInterventions.Where(a => a.ProjectId == id);
            var teacherProposal = pullNumber.HasValue && (intervention?.PullRequestNumber == pullNumber ||
                await activity.AnyAsync(a => a.PullRequestNumber == pullNumber, ct));
            if (result.Status == "missing" && (repo.ReadmeSha != null || repo.ReadmeStatus == "removed"))
                result = result with { Status = "removed" };
            // A starter repository can already have a long README. Remember the first
            // confirmed default-branch version, including “no file”, across every poll.
            // Never adopt the client's unverified base SHA as the template baseline.
            if (repo.Template != null && repo.ReadmeBaselineSha == null && result.Status is "synced" or "missing")
                repo.ReadmeBaselineSha = repo.ReadmeSha ?? (repo.ReadmeStatus == "missing" ? "" : result.Sha ?? "");
            // Keep the last common copy if the file disappears. Re-creation requires explicit confirmation.
            if (result.Sha != null)
            {
                var fingerprint = ContentHash(result.Text!);
                var match = (await activity.Where(a => a.ContentHash == fingerprint).ToArrayAsync(ct))
                    .MaxBy(a => a.RequestedUtc);
                repo.ReadmeByTeacher = match != null;
                if (match != null)
                {
                    match.ConfirmedUtc ??= result.CheckedUtc;
                    result = result with { Author = "Underviser", ChangedUtc = result.ChangedUtc ?? match.ConfirmedUtc };
                }
                repo.ReadmeText = result.Text;
                repo.ReadmeAuthor = result.Author;
                repo.ReadmeChangedUtc = result.ChangedUtc;
            }
            else if (repo.ReadmeText != null)
                result = result with { Message = "README.md er slettet eller omdøbt på GitHub.", Text = repo.ReadmeText };
            result = result with { TeacherEdit = repo.ReadmeByTeacher, TeacherProposal = teacherProposal };
            repo.ReadmeSha = result.Sha;
            repo.DefaultBranch = result.Branch;
            repo.ReadmeCheckedUtc = result.CheckedUtc;
            repo.PullRequestUrl = result.PullRequestUrl;
            repo.PullRequestNumber = pullNumber;
            repo.ReadmeStatus = result.Status;
        }
        catch (ClassroomGitHubException ex) when (ex.StatusCode != 400)
        {
            repo.ReadmeStatus = ex.StatusCode is 403 or 404 ? "access" : "error";
            result = new(repo.ReadmeStatus, repo.DefaultBranch, repo.ReadmeSha, repo.ReadmeText, repo.ReadmeAuthor,
                repo.ReadmeChangedUtc, repo.ReadmeCheckedUtc, repo.PullRequestUrl, ex.Message, repo.ReadmeByTeacher);
        }
        // A refresh after changing the goal or resuming automation must not turn
        // old text into a new submission. Commit a new SHA and its receipt together.
        var changed = !teacher && !repo.ReadmeByTeacher && result.Status == "synced" && result.Sha != null && previousSha != result.Sha
            && result.Sha != repo.ReadmeBaselineSha && !string.IsNullOrWhiteSpace(result.Text) && repo.Status == "ready";
        await using var tx = changed && db.Database.CurrentTransaction == null
            ? await db.Database.BeginTransactionAsync(ct) : null;
        repo.Version++;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            // An older poll must never replace a newer acknowledged state.
            throw new ClassroomGitHubException(409, "Der kom en ny version imens. Hent README igen.");
        }
        if (changed) await ProjectQuestAwards.ReadmeAsync(db, id, editor, result.Sha!, ct);
        if (tx != null) await tx.CommitAsync(ct);
        return result;
    }
}
