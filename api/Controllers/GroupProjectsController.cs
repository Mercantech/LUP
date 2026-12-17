using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/group-projects")]
public sealed partial class GroupProjectsController(AppDbContext db, GitHubClassroomClient? github = null) : ControllerBase
{
    private readonly ProjectAccess access = new(db);

    [HttpGet]
    public async Task<IActionResult> List(Guid? holdId, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        var teacher = false;
        string[] ungrouped = [];
        ProjectHoldSettings? settings = null;
        ArchivedGroupProject[] archived = [];
        var missing = 0;
        var query = access.EditableProjects(User);
        if (holdId is Guid id)
        {
            var holds = new CourseAccess(db);
            if (!await holds.AccessibleHolds(User).AnyAsync(h => h.Id == id && !h.Archived, ct)) return NotFound();
            teacher = await holds.CanManageAsync(id, User, ct);
            if (teacher)
            {
                var active = ProjectAccess.Active(db).Where(p => p.HoldId == id);
                archived = await db.GroupProjects.Where(p => p.HoldId == id && p.Archived &&
                        !db.LearningGroupSets.Any(s => s.Id == p.Group.GroupSetId && s.Archived))
                    .OrderBy(p => p.Title).Select(p => new ArchivedGroupProject(p.Id, p.Title, p.Group.Name, p.Version)).ToArrayAsync(ct);
                ungrouped = await db.Memberships.Where(m => m.HoldId == id && m.Source != "teacher" &&
                    !active.Any(p => p.Group.Members.Any(g => g.MembershipId == m.Id)))
                    .OrderBy(m => m.DisplayName).Select(m => m.DisplayName ?? "Elev").ToArrayAsync(ct);
                missing = await db.LearningGroups.CountAsync(g => g.HoldId == id &&
                    !db.GroupProjects.Any(p => p.GroupId == g.Id), ct);
                settings = await db.ProjectHoldSettings.SingleOrDefaultAsync(x => x.HoldId == id, ct);
            }
            query = access.ReadableProjects(User).Where(p => p.HoldId == id);
        }
        return Ok(new GroupProjectBoard(await Cards(query, sub, teacher, ct), teacher, ungrouped,
            settings?.AutomationPaused == true, settings?.Version ?? 0, missing, archived));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        var result = await Cards(access.ReadableProjects(User).Where(p => p.Id == id), sub,
            await access.CanManageAsync(id, User, ct), ct);
        return result.Length == 0 ? NotFound() : Ok(result[0]);
    }

    [HttpPut("{id:guid}/archive")]
    public async Task<IActionResult> Archive(Guid id, ProjectSwitch input, CancellationToken ct)
    {
        var holds = new CourseAccess(db).AccessibleHolds(User, manageOnly: true);
        var project = await db.GroupProjects.Where(p => p.Id == id && p.HoldId == p.Group.HoldId &&
                holds.Any(h => h.Id == p.HoldId && !h.Archived) &&
                !db.LearningGroupSets.Any(s => s.Id == p.Group.GroupSetId && s.Archived))
            .SingleOrDefaultAsync(ct);
        if (project == null) return NotFound();
        if (project.Version != input.Version) return Conflict(new { error = "project_changed" });
        if (input.Paused && await db.ProjectMediaReceipts.AnyAsync(m => m.ProjectId == id && m.State == "received", ct))
            return Conflict(new { error = "processing" });
        project.Archived = input.Paused;
        project.Version++;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { error = "project_changed" }); }
        return NoContent();
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Edit(Guid id, EditGroupProject input, CancellationToken ct)
    {
        var p = await access.ReadableProjects(User).Include(p => p.Group).SingleOrDefaultAsync(p => p.Id == id, ct);
        if (p == null) return NotFound();
        if (p.Version != input.Version) return Conflict(new { error = "project_changed" });
        if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 180 || input.Description is null ||
            input.Description.Length > 4000 || input.EndsOn < input.StartsOn) return BadRequest();
        var title = input.Title.Trim();
        var groupName = input.GroupName?.Trim();
        if (groupName != null)
        {
            if (groupName.Length is 0 or > 120 || input.GroupName!.Any(char.IsControl))
                return BadRequest(new { error = "invalid_group_name" });
            if (input.GroupVersion != p.Group.Version) return Conflict(new { error = "group_changed" });
            if (groupName != p.Group.Name && title == p.Title)
            {
                var pattern = await db.ProjectHoldSettings.Where(x => x.HoldId == p.HoldId)
                    .Select(x => x.TitlePattern).SingleOrDefaultAsync(ct);
                if (p.Title == EditGroupProject.SuggestedTitle(pattern, p.Group.Name))
                    title = EditGroupProject.SuggestedTitle(pattern, groupName);
            }
        }
        // Student-created Classroom groups share the same name scope and lock as CreateGroup.
        var classroomQuest = groupName != null && groupName != p.Group.Name && p.Group.GroupSetId is Guid setId
            ? await db.ClassroomAssignments.Where(a => a.StudentGroupSetId == setId && a.Quest.HoldId == p.HoldId)
                .Select(a => (Guid?)a.QuestId).FirstOrDefaultAsync(ct)
            : null;
        var descriptionChanged = !UserClaims.IsTeacher(User) && input.Description.Trim() != p.Description;
        var editor = UserClaims.GetSub(User);
        if (descriptionChanged) await ProjectQuestDefaults.EnsureAsync(db, p.HoldId, ct);
        await using var tx = classroomQuest.HasValue || descriptionChanged ? await db.Database.BeginTransactionAsync(ct) : null;
        if (descriptionChanged) await ProjectQuestAwards.LockDescriptionAsync(db, p.HoldId, ct);
        if (classroomQuest is Guid questId)
        {
            await QuestWriteLock.AcquireAsync(db, questId, ct);
            if (await db.LearningGroups.AnyAsync(g => g.Id != p.GroupId && g.GroupSetId == p.Group.GroupSetId &&
                    g.Name.ToLower() == groupName!.ToLower(), ct))
                return Conflict(new { error = "group_name_taken" });
        }
        if (descriptionChanged)
            await db.LearningGroups.Where(g => g.Id == p.GroupId)
                .ExecuteUpdateAsync(s => s.SetProperty(g => g.Version, g => g.Version), ct);
        if (input.CourseIds != null)
        {
            if (!await access.CanManageAsync(id, User, ct)) return Forbid();
            var ids = input.CourseIds.Distinct().ToArray();
            if (await db.TeachingCourses.CountAsync(c => c.HoldId == p.HoldId && !c.Archived && ids.Contains(c.Id), ct) != ids.Length)
                return BadRequest(new { error = "invalid_course" });
            var current = await db.GroupProjectCourses.Where(x => x.ProjectId == id).ToListAsync(ct);
            db.GroupProjectCourses.RemoveRange(current.Where(c => !ids.Contains(c.CourseId)));
            foreach (var courseId in ids.Except(current.Select(x => x.CourseId)))
                db.GroupProjectCourses.Add(new() { ProjectId = id, CourseId = courseId });
            p.StartsOn = input.StartsOn;
            p.EndsOn = input.EndsOn;
        }
        if (groupName != null && groupName != p.Group.Name)
        {
            p.Group.Name = groupName;
            p.Group.Version++;
        }
        p.Title = title;
        p.Description = input.Description.Trim();
        p.Version++;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { error = "project_changed" }); }
        if (descriptionChanged && editor is Guid subject)
            await ProjectQuestAwards.DescriptionAsync(db, id, subject, ct);
        if (tx != null) await tx.CommitAsync(ct);
        return NoContent();
    }

    private async Task<ProjectCard[]> Cards(IQueryable<GroupProject> query, Guid sub, bool teacher, CancellationToken ct)
    {
        // Compose the worker's eligibility rules into the cards query, without per-card calls.
        var automatic = ProjectGitService.AutomaticCandidates(db, github?.ManagedGit == true);
        var destinations = ProjectGitService.Destinations(db);
        var rows = await query.AsNoTracking().OrderBy(p => p.Title).ThenBy(p => p.Id).Select(p => new
        {
            Project = p, p.Hold.Name, p.Hold.ForloebId, p.Hold.TemplateSlug,
            GroupName = p.Group.Name, p.Group.GroupSetId, GroupVersion = p.Group.Version,
            TitlePattern = db.ProjectHoldSettings.Where(x => x.HoldId == p.HoldId).Select(x => x.TitlePattern).FirstOrDefault(),
            SetName = db.LearningGroupSets.Where(s => s.Id == p.Group.GroupSetId).Select(s => s.Name).FirstOrDefault(),
            ClassName = db.ProjectHoldSettings.Where(x => x.HoldId == p.HoldId).Select(x => x.ClassName).FirstOrDefault(),
            Teacher = db.ProfileNames.Where(n => n.UserSub == p.Hold.Forloeb.CreatedBySub).Select(n => n.DisplayName).FirstOrDefault(),
            Cover = db.ProjectMedia.Where(m => m.ProjectId == p.Id && m.Kind == "image").OrderByDescending(m => m.Version)
                .Select(m => (Guid?)m.FileAssetId).FirstOrDefault(),
            CoverAlt = db.ProjectMedia.Where(m => m.ProjectId == p.Id && m.Kind == "image").OrderByDescending(m => m.Version)
                .Select(m => m.Title).FirstOrDefault(),
            Videos = db.ProjectMedia.Count(m => m.ProjectId == p.Id && m.Kind == "video"),
            Processing = db.ProjectMediaReceipts.Any(m => m.ProjectId == p.Id && m.State == "received"),
            Pages = db.NotebookDocuments.Count(n => n.Notebook!.ProjectId == p.Id && !n.ProjectMemberLeft),
            Repo = db.ProjectRepositories.Where(r => r.ProjectId == p.Id).Select(r => r.Status).FirstOrDefault(),
            Readme = db.ProjectRepositories.Where(r => r.ProjectId == p.Id).Select(r => r.ReadmeStatus).FirstOrDefault(),
            Auto = db.ProjectGitPolicies.Where(r => r.HoldId == p.HoldId &&
                destinations.Any(b => b.Id == r.BindingId && b.HoldId == r.HoldId))
                .Select(r => (bool?)(p.DeferredStandardRepository ? r.AllowEmpty : r.AutoProvision)).FirstOrDefault() ??
                (automatic.Any(a => a.Id == p.Id) ? (bool?)true : null),
            AutomationPaused = db.ProjectHoldSettings.Any(s => s.HoldId == p.HoldId && s.AutomationPaused),
            Paused = db.ProjectGitPolicies.Any(r => r.HoldId == p.HoldId && r.Paused) ||
                db.ProjectHoldSettings.Any(s => s.HoldId == p.HoldId && s.AutomationPaused),
            Members = p.Group.Members.OrderBy(m => m.Membership.DisplayName).Select(m => new
            {
                m.MembershipId, m.Membership.DisplayName, IsMe = m.Membership.UserSub == sub,
                Missing = !db.ProjectGitGrants.Any(g => g.ProjectId == m.GroupId && g.UserSub == m.Membership.UserSub && g.Status == "active")
            }).ToArray()
        }).ToArrayAsync(ct);
        if (rows.Length == 0) return [];
        var ids = rows.Select(r => r.Project.Id).ToArray();
        var holds = rows.Select(r => r.Project.HoldId).Distinct().ToArray();
        var courses = await db.TeachingCourses.AsNoTracking().Where(c => holds.Contains(c.HoldId) && !c.Archived && (teacher || c.Published))
            .OrderBy(c => c.Title).Select(c => new { c.Id, c.HoldId, c.Title, c.LearningObjectives, c.Published }).ToArrayAsync(ct);
        var links = await db.GroupProjectCourses.AsNoTracking().Where(x => ids.Contains(x.ProjectId)).ToArrayAsync(ct);
        var subjects = await db.HoldLearningGoals.Where(g => holds.Contains(g.HoldId))
            .Select(g => new { g.HoldId, g.SubjectName }).Distinct().ToArrayAsync(ct);
        var quests = await db.LearningQuests.Where(q => holds.Contains(q.HoldId) && q.SubmissionMode != "individual"
            && (q.Published || teacher && q.ProjectRequirement == null)).Select(q => new
            {
                q.Id, q.HoldId, q.GroupSetId, q.Title, q.ProjectVideo, q.Published, q.DeadlineUtc, q.AudienceMode,
                q.ProjectRequirement, q.ProjectMinWords,
                Groups = db.QuestAudienceGroups.Where(a => a.QuestId == q.Id).Select(a => a.GroupId).ToArray(),
                Members = db.QuestAudienceMemberships.Where(a => a.QuestId == q.Id).Select(a => a.MembershipId).ToArray(),
                Courses = db.TeachingCourseResources.Where(r => r.Kind == "quest" && r.ResourceId == q.Id).Select(r => r.CourseId).ToArray()
            }).AsSplitQuery().ToArrayAsync(ct);
        var readmes = quests.Any(q => q.ProjectRequirement == "readme")
            ? (await db.ProjectRepositories.AsNoTracking().Where(r => ids.Contains(r.ProjectId) &&
                r.Status == "ready" && r.ReadmeStatus == "synced" && r.ReadmeSha != null && !r.ReadmeByTeacher)
                .Select(r => new { r.ProjectId, r.ReadmeText, Template = r.ReadmeSha == r.ReadmeBaselineSha })
                .ToArrayAsync(ct)).ToDictionary(r => r.ProjectId, r => (Words: ProjectQuestWords.Count(r.ReadmeText), r.Template))
            : [];
        var submissions = await db.SubmissionRevisions.Where(r => r.Submission.GroupId.HasValue && ids.Contains(r.Submission.GroupId.Value) &&
                (teacher || r.Participants.Any(a => a.UserSub == sub || a.UserSub == null &&
                    db.Memberships.Any(m => m.Id == a.MembershipId && m.UserSub == sub))))
            .Select(r => new
            {
                r.SubmissionId, r.Submission.GroupId, r.Submission.QuestId, r.Number,
                Decisions = r.Feedback.Where(f => f.Decision != null).Select(f => new { f.Decision, f.CreatedAtUtc }).ToArray(),
                r.Submission.State,
                Members = r.Participants.Select(a => a.MembershipId).ToArray(),
                Feedback = r.Feedback.Count(f => !f.AutomaticProjectVideo && !f.AutomaticProjectQuest)
            }).AsSplitQuery().ToArrayAsync(ct);
        return rows.Select(row =>
        {
            var p = row.Project;
            var options = courses.Where(c => c.HoldId == p.HoldId).Select(c =>
                new ProjectCourseOption(c.Id, c.Title, c.LearningObjectives,
                    links.Any(l => l.ProjectId == p.Id && l.CourseId == c.Id), c.Published)).ToArray();
            var summary = quests.Where(q => q.HoldId == p.HoldId && (q.GroupSetId == null || q.GroupSetId == row.GroupSetId)
                && q.Courses.All(id => options.Any(c => c.Selected && c.Id == id))
                && (q.AudienceMode == "hold" || q.AudienceMode == "groups" && q.Groups.Contains(p.Id)
                    || q.AudienceMode == "students" && row.Members.Length > 0 && row.Members.All(m => q.Members.Contains(m.MembershipId))))
                .OrderByDescending(q => q.ProjectVideo).ThenBy(q => q.DeadlineUtc).Select(q =>
                {
                    var history = submissions.Where(r => r.GroupId == p.Id && r.QuestId == q.Id).ToArray();
                    var last = history.MaxBy(r => r.Number);
                    var approved = history.Where(r =>
                            (r.Decisions.MaxBy(d => d.CreatedAtUtc)?.Decision ?? (r == last ? r.State : null)) == "approved")
                        .SelectMany(r => r.Members).Distinct().ToArray();
                    var readme = readmes.GetValueOrDefault(p.Id);
                    int? words = q.ProjectRequirement switch
                    {
                        "description" => ProjectQuestWords.Count(p.Description),
                        "readme" => readme.Template ? 0 : readme.Words,
                        _ => null
                    };
                    return new ProjectQuestSummary(q.Id, q.Title, q.DeadlineUtc, q.ProjectVideo, q.Published,
                        last?.SubmissionId, last?.Number ?? 0, approved, history.Sum(r => r.Feedback),
                        q.ProjectRequirement, q.ProjectMinWords, words,
                        row.Members.Length > 0 && row.Members.All(m => approved.Contains(m.MembershipId)),
                        q.ProjectRequirement == "readme" && readme.Template);
                }).ToArray();
            return new ProjectCard(p.Id, p.HoldId, row.ForloebId, row.Name, row.ClassName ?? "",
                HoldTemplateSetup.Find(row.TemplateSlug)?.Title ?? "Egen plan", row.GroupName, row.SetName ?? "Uden gruppesæt",
                p.Title, p.Description, row.Teacher ?? "", p.StartsOn, p.EndsOn, p.Version, teacher,
                row.Members.Any(m => m.IsMe), row.Members.Select(m => m.DisplayName ?? "Elev").ToArray(),
                subjects.Where(s => s.HoldId == p.HoldId).Select(s => s.SubjectName).Order().ToArray(), options,
                row.Cover, row.Videos, row.Pages, row.Repo ?? (p.GitPaused || row.Paused ? "paused" :
                    row.Auto == true ? "pending" : row.Auto == false ? "choice" : "setup"), row.Readme ?? "",
                row.Members.Any(m => (m.IsMe || teacher) && m.Missing), summary, p.Imported, p.GitPaused, row.Processing, row.CoverAlt,
                row.GroupVersion, p.Title == EditGroupProject.SuggestedTitle(row.TitlePattern, row.GroupName)
                    ? row.TitlePattern ?? "{gruppe}" : null, row.AutomationPaused);
        }).ToArray();
    }
}
