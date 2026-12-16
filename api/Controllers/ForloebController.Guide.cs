using System.Security.Cryptography;
using System.Text.Json;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Integrations.Lectio;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

public partial class ForloebController
{
    [HttpGet("guide")]
    public async Task<IActionResult> Options(CancellationToken ct)
    {
        if (!UserClaims.IsTeacher(User) || UserClaims.GetSub(User) is not Guid owner) return Forbid();
        var draft = await db.ProjectHoldDrafts.AsNoTracking().SingleOrDefaultAsync(d => d.TeacherSub == owner, ct);
        var teachers = await db.ProfileNames.Where(n => n.UserSub != owner && db.Forloeb.Any(f => f.CreatedBySub == n.UserSub))
            .OrderBy(n => n.DisplayName).Select(n => new GuideChoice(n.UserSub, n.DisplayName)).ToArrayAsync(ct);
        var preferred = await ProjectGitService.PreferredConnectionAsync(db, owner, ct);
        return Ok(new GuideOptions(teachers, preferred is Guid id ? [new GuideChoice(id, ProjectGitDefaults.Organization)] : [],
            draft == null ? null : JsonSerializer.Deserialize<ProjectHoldGuide>(draft.Content),
            github?.ManagedGit == true, github?.ManagedGit == true ? github.ManagedTemplates : null));
    }

    [HttpPut("guide/draft")]
    public async Task<IActionResult> Draft(ProjectHoldGuide input, CancellationToken ct)
    {
        if (!UserClaims.IsTeacher(User) || UserClaims.GetSub(User) is not Guid owner) return Forbid();
        if (input.RequestId == Guid.Empty || input.Step is < 1 or > 6 || input.Pupils is not { Count: <= 250 } ||
            input.Standards == null || input.Teachers == null || input.Pupils.Any(p => p == null) ||
            input.Standards.Any(q => q == null)) return BadRequest();
        if (await db.ProjectHoldSettings.AnyAsync(s => s.TeacherSub == owner && s.RequestId == input.RequestId, ct))
            return Conflict(new { error = "hold_exists" });
        var draft = await db.ProjectHoldDrafts.SingleOrDefaultAsync(x => x.TeacherSub == owner, ct);
        if (input.DraftVersion != (draft?.Version ?? 0)) return Conflict(new { error = "draft_changed" });
        if (draft == null)
        {
            draft = new() { TeacherSub = owner };
            db.ProjectHoldDrafts.Add(draft);
        }
        input.DraftVersion = ++draft.Version;
        draft.Content = JsonSerializer.Serialize(input);
        if (draft.Content.Length > 1_000_000) return BadRequest();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Conflict(new { error = "draft_changed" }); }
        return Ok(input.DraftVersion);
    }

    [HttpGet("guide/plan/{slug}")]
    public async Task<IActionResult> GuidePlanFor(string slug, CancellationToken ct)
    {
        if (!UserClaims.IsTeacher(User)) return Forbid();
        var template = HoldTemplateSetup.Find(slug);
        if (template == null) return NotFound();
        var list = await HoldTemplateSetup.LoadGoalsAsync(Guid.Empty, template, goals, ct);
        if (list == null) return StatusCode(503, new { error = "hold_template_goals_unavailable" });
        var quests = await StandardQuestCopies.Catalog(db.StandardQuests.Where(q => q.Plans.Any(p => p.TemplateSlug == template.Slug)))
            .ToArrayAsync(ct);
        return Ok(new GuidePlan(list.Select(g => g.SubjectName.Trim()).Where(n => n.Length > 0).Distinct().ToArray(),
            list.Select(g => $"{g.SubjectName} · {g.Number}. {g.Text}").ToArray(), quests));
    }

    private static string Fingerprint(ProjectHoldGuide setup) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(setup)));

    private async Task<ActionResult?> ReplayAsync(ProjectHoldGuide setup, Guid owner, CancellationToken ct)
    {
        if (setup.RequestId == Guid.Empty) return BadRequest();
        var saved = await (from s in db.ProjectHoldSettings join h in db.Hold on s.HoldId equals h.Id
            where s.TeacherSub == owner && s.RequestId == setup.RequestId
            select new { s.Fingerprint, h.ForloebId, h.Id }).SingleOrDefaultAsync(ct);
        if (saved == null) return null;
        return saved.Fingerprint == Fingerprint(setup) ? Ok(new { id = saved.ForloebId, hold = new { id = saved.Id } })
            : Conflict(new { error = "setup_changed" });
    }

    private async Task<ActionResult?> StageGuideAsync(ProjectHoldGuide setup, Hold hold, Guid owner,
        List<Membership>? imported, CancellationToken ct)
    {
        if (setup.Name is not { Length: > 0 and <= 200 } || setup.Description is not { Length: <= 2000 } ||
            setup.SubjectName?.Length > 120 || setup.SubjectName?.Any(char.IsControl) == true ||
            setup.ClassName is not { Length: <= 200 } || setup.EndsOn < setup.StartsOn ||
            setup.TitlePattern is not { Length: > 0 and <= 68 } || !setup.TitlePattern.Contains("{gruppe}") ||
            setup.TitlePattern.IndexOf("{gruppe}", StringComparison.Ordinal) != setup.TitlePattern.LastIndexOf("{gruppe}", StringComparison.Ordinal) ||
            setup.Pupils is not { Count: <= 250 } || setup.Pupils.Any(p => p == null || string.IsNullOrWhiteSpace(p.Name) ||
                p.Name.Length > 200 || p.Group is not { Length: <= 120 } || p.UserSub == Guid.Empty ||
                p.LectioId is { Length: > 64 } || p.UserSub == null && string.IsNullOrWhiteSpace(p.LectioId)) ||
            setup.Teachers is not { Count: <= 30 } ||
            setup.Standards == null || setup.Standards.Any(q => q == null) ||
            setup.Templates is not { Length: <= 4000 } || setup.TemplateNames().Length > 20 ||
            (!setup.AllowEmpty && setup.TemplateNames().Length == 0) || setup.CourseTitle is not { Length: <= 200 } ||
            setup.Goals is not { Length: <= 8000 } || setup.GroupSet is not { Length: <= 120 })
            return BadRequest(new { error = "invalid_guide" });
        if (!ProjectQuestDefaults.Valid(setup.ProjectQuests)) return BadRequest(new { error = "invalid_readme_words" });
        var fingerprint = Fingerprint(setup);
        // Keep the original request unchanged for idempotent retries after a concurrent save.
        if (setup.GroupMode is "solo" or "random")
        {
            setup = JsonSerializer.Deserialize<ProjectHoldGuide>(JsonSerializer.SerializeToUtf8Bytes(setup))!;
            setup.NormalizeGeneratedGroups();
        }
        if (setup.Groups().Any(g => g.Count() > 100)) return BadRequest(new { error = "invalid_guide" });
        var teachers = setup.Teachers.Distinct().Where(t => t != owner).ToArray();
        if (await db.Forloeb.Where(f => teachers.Contains(f.CreatedBySub)).Select(f => f.CreatedBySub).Distinct().CountAsync(ct) != teachers.Length)
            return BadRequest(new { error = "invalid_teacher" });
        foreach (var teacher in teachers) db.ProjectHoldTeachers.Add(new() { HoldId = hold.Id, TeacherSub = teacher });

        var lectioIds = setup.Pupils.Where(p => !string.IsNullOrWhiteSpace(p.LectioId)).Select(p => p.LectioId!.Trim()).ToArray();
        if (lectioIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != lectioIds.Length ||
            imported != null && imported.Count != setup.Pupils.Count) return Conflict(new { error = "roster_changed" });
        IReadOnlyDictionary<string, Guid> linked = new Dictionary<string, Guid>();
        if (imported == null && lectioIds.Length > 0)
        {
            try { linked = await lectio.ResolveAuthLinksAsync(lectioIds, RequireBearer(), ct); }
            catch (Exception ex) when (ex is LectioCollectorException or HttpRequestException or UnauthorizedAccessException)
            { return StatusCode(503, new { error = "lectio_unavailable" }); }
        }
        var members = new Dictionary<GuidePupil, Membership>();
        var seen = new HashSet<Guid>();
        foreach (var pupil in setup.Pupils)
        {
            var key = string.IsNullOrWhiteSpace(pupil.LectioId) ? null : pupil.LectioId.Trim();
            Membership? member;
            if (imported != null)
                member = imported.SingleOrDefault(m => key != null && key.Equals(m.LectioId, StringComparison.OrdinalIgnoreCase));
            else
            {
                member = new Membership
                {
                    Id = Guid.NewGuid(), HoldId = hold.Id, DisplayName = pupil.Name.Trim(), LectioId = key,
                    UserSub = key == null ? pupil.UserSub : linked.TryGetValue(key, out var sub) ? sub : null,
                    Source = "manual", CreatedAtUtc = DateTimeOffset.UtcNow
                };
                db.Memberships.Add(member);
            }
            if (member == null || member.UserSub != pupil.UserSub || member.UserSub is Guid account && !seen.Add(account))
                return Conflict(new { error = "roster_changed" });
            members.Add(pupil, member);
        }

        var course = db.TeachingCourses.Local.SingleOrDefault(c => c.HoldId == hold.Id);
        if (course != null && string.IsNullOrWhiteSpace(setup.CourseTitle)) return BadRequest(new { error = "missing_course" });
        if (!string.IsNullOrWhiteSpace(setup.CourseTitle))
        {
            if (course == null)
            {
                course = new TeachingCourse { Id = Guid.NewGuid(), HoldId = hold.Id, Description = setup.Description };
                db.TeachingCourses.Add(course);
            }
            course.Title = setup.CourseTitle.Trim();
            course.LearningObjectives = setup.Goals;
            course.StartsOn = setup.StartsOn;
            course.EndsOn = setup.EndsOn;
            course.Published = setup.PublishCourse;
        }
        if (setup.PublishVideo && setup.Video && setup.LinkCourse && course is { Published: false })
            return BadRequest(new { error = "unpublished_course" });
        var config = new ProjectHoldSettings
        {
            HoldId = hold.Id, TeacherSub = owner, RequestId = setup.RequestId, Fingerprint = fingerprint,
            SubjectName = string.IsNullOrWhiteSpace(setup.SubjectName) ? null : setup.SubjectName.Trim(),
            ClassName = setup.ClassName.Trim(), TitlePattern = setup.TitlePattern.Trim(), StartsOn = setup.StartsOn, EndsOn = setup.EndsOn,
            DefaultCourseId = setup.LinkCourse ? course?.Id : null, AllowEmpty = setup.AllowEmpty,
            Templates = string.Join('\n', setup.TemplateNames()), Version = 1
        };
        db.ProjectHoldSettings.Add(config);
        ClassroomOrganizationBinding? binding = null;
        if (setup.BindingId.HasValue)
        {
            var selectedBinding = await ProjectGitService.Destinations(db).AsNoTracking()
                .SingleOrDefaultAsync(b => b.Id == setup.BindingId && b.TeacherSub == owner, ct);
            if (selectedBinding == null || github == null) return BadRequest(new { error = "invalid_git" });
            binding = ProjectGitService.ForHold(selectedBinding, hold.Id);
        }
        else if (github?.ManagedGit == true)
            binding = ProjectGitService.ManagedBinding(hold.Id, github);
        if (binding != null && github != null)
        {
            db.ClassroomBindings.Add(binding);
            try
            {
                // A standard repository needs no remote lookup until the first group is ready.
                db.ProjectGitPolicies.Add(setup.TemplateNames().Length == 0
                    ? new ProjectGitPolicy { HoldId = hold.Id, BindingId = binding.Id, AllowEmpty = true, AutoProvision = true, Version = 1 }
                    : await ProjectGitService.MakePolicyAsync(github, binding, setup.AllowEmpty, setup.TemplateNames(), ct));
            }
            catch (Exception ex) when (ex is ClassroomGitHubException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            { return BadRequest(new { error = "invalid_git" }); }
        }
        Guid? setId = null;
        if (setup.Groups().Any() || setup.Video && setup.LimitToSet)
        {
            if (string.IsNullOrWhiteSpace(setup.GroupSet)) return BadRequest(new { error = "missing_group_set" });
            setId = Guid.NewGuid();
            db.LearningGroupSets.Add(new() { Id = setId.Value, HoldId = hold.Id, Name = setup.GroupSet.Trim() });
        }
        foreach (var grouping in setup.Groups())
        {
            var group = new LearningGroup { Id = Guid.NewGuid(), HoldId = hold.Id, GroupSetId = setId, Name = grouping.Key };
            foreach (var pupil in grouping) group.Members.Add(new() { Membership = members[pupil], MembershipId = members[pupil].Id });
            db.LearningGroups.Add(group);
        }

        var selected = setup.Standards.Where(q => q.Selected).ToArray();
        var selectedIds = selected.Select(q => q.Id).ToArray();
        var standards = await db.StandardQuests.Where(q => selectedIds.Contains(q.Id) &&
            q.Plans.Any(p => p.TemplateSlug == hold.TemplateSlug)).ToDictionaryAsync(q => q.Id, ct);
        if (standards.Count != selected.Length) return Conflict(new { error = "standards_changed" });
        foreach (var item in selected)
        {
            var source = standards[item.Id];
            if (source.Version != item.Version || !QuestDefinition.IsValid(item.Title, item.Description, source.SubmissionMode, source.Kind))
                return Conflict(new { error = "standards_changed" });
            var quest = StandardQuestCopies.Draft(hold.Id, source);
            quest.Title = item.Title.Trim();
            quest.Description = item.Description;
            quest.Published = item.Published;
            if (quest.Published && course is { Published: false } && setup.LinkCourse) return BadRequest(new { error = "unpublished_course" });
            AddQuest(quest);
        }
        if (setup.Video)
        {
            if (!QuestDefinition.IsValid(setup.VideoTitle, setup.VideoDescription, "group", "main") || !QuestDefinition.ValidRewards(setup.Xp, setup.Gold))
                return BadRequest(new { error = "invalid_video_quest" });
            AddQuest(QuestDefinition.Create(new SaveQuest(hold.Id, setup.VideoTitle, setup.VideoDescription, "group",
                setup.PublishVideo, setup.DeadlineUtc, GroupSetId: setup.LimitToSet ? setId : null,
                RewardXp: setup.Xp, RewardGold: setup.Gold, ProjectVideo: true)));
        }
        var customVideo = db.LearningQuests.Local.Any(q => q.HoldId == hold.Id && q.ProjectVideo);
        ProjectQuestDefaults.Apply(db, hold.Id, setup.ProjectQuests, 1, customVideo, []);
        var draft = await db.ProjectHoldDrafts.SingleOrDefaultAsync(d => d.TeacherSub == owner, ct);
        if (draft != null && JsonSerializer.Deserialize<ProjectHoldGuide>(draft.Content)?.RequestId == setup.RequestId)
        {
            if (draft.Version != setup.DraftVersion) return Conflict(new { error = "draft_changed" });
            db.ProjectHoldDrafts.Remove(draft);
        }
        return null;

        void AddQuest(LearningQuest quest)
        {
            db.LearningQuests.Add(quest);
            if (course != null && setup.LinkCourse) db.TeachingCourseResources.Add(new() { CourseId = course.Id, Kind = "quest", ResourceId = quest.Id });
        }
    }
}
