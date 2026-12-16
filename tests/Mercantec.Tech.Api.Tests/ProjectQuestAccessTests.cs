using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GitHubClassroomWorkflowTests
{
    private QuestsController RequirementQuests(Guid user) => new(db, new(db)) { ControllerContext = As(user).ControllerContext };
    private SubmissionsController RequirementSubmissions(Guid user) => new(db, new(db)) { ControllerContext = As(user).ControllerContext };
    private ProjectVideoSettingsController VideoSettings() => new(db, new(db)) { ControllerContext = As(teacher).ControllerContext };

    [Fact]
    public async Task Project_requirements_are_visible_but_cannot_be_edited_or_redeemed_manually()
    {
        var project = await SoloAsync();
        var quests = Read<QuestView[]>(await RequirementQuests(alice).List(hold, default))
            .Where(q => q.ProjectRequirement != null).ToArray();
        Assert.Equal(new[] { "description", "image", "logbook", "readme", "video" }, quests.Select(q => q.ProjectRequirement).Order());
        foreach (var q in quests)
        {
            Assert.Equal(project, Assert.Single(q.AllowedGroupIds!));
            Assert.IsType<NotFoundResult>(await RequirementQuests(bob).Get(q.Id, default));
            Assert.IsType<NotFoundResult>(await RequirementSubmissions(alice).Start(new(q.Id, project), default));
            Assert.IsType<ConflictObjectResult>(await RequirementQuests(teacher).Update(q.Id,
                new(hold, "Ændret", "", "group", true, null, RewardXp: 999, ProjectVideo: true), default));
            Assert.IsType<NotFoundResult>(await As(teacher).Save(q.Id, new(binding, null), default));
            Assert.IsType<NotFoundResult>(await VideoSettings().Set(hold, q.Id, new(true), default));
        }
        Assert.Empty(Read<ProjectVideoSetting[]>(await VideoSettings().List(hold, default)));
        Assert.Empty(await db.ClassroomAssignments.ToArrayAsync());
        Assert.Empty(await db.QuestSubmissions.ToArrayAsync());
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());

        db.ProjectHoldSettings.Add(new() { HoldId = hold, TeacherSub = teacher, AutomationPaused = true });
        await db.SaveChangesAsync();
        Assert.True(Read<QuestView>(await RequirementQuests(alice).Get(quests[0].Id, default)).ProjectAutomationPaused);
        await db.GroupProjects.Where(p => p.Id == project).ExecuteUpdateAsync(s => s.SetProperty(p => p.Archived, true));
        Assert.IsType<NotFoundResult>(await RequirementQuests(alice).Get(quests[0].Id, default));
    }

    [Fact]
    public async Task Manual_video_setting_hides_and_restores_the_same_automatic_quest()
    {
        await SoloAsync();
        var manual = await db.LearningQuests.SingleAsync(q => q.Id == quest);
        manual.SubmissionMode = "group";
        await db.SaveChangesAsync();
        var videoId = await db.LearningQuests.Where(q => q.ProjectRequirement == "video").Select(q => q.Id).SingleAsync();
        Assert.True(Read<bool>(await VideoSettings().Set(hold, quest, new(true), default)));
        foreach (var user in new[] { alice, teacher })
        {
            Assert.IsType<NotFoundResult>(await RequirementQuests(user).Get(videoId, default));
            Assert.IsType<NotFoundResult>(await RequirementSubmissions(user).List(videoId, default));
            Assert.DoesNotContain(Read<QuestView[]>(await RequirementQuests(user).List(hold, default)), q => q.Id == videoId);
        }

        Assert.True(Read<bool>(await VideoSettings().Set(hold, quest, new(false), default)));
        Assert.Equal("video", Read<QuestView>(await RequirementQuests(alice).Get(videoId, default)).ProjectRequirement);
    }

    [Fact]
    public async Task An_existing_draft_cannot_be_used_to_bypass_project_requirements()
    {
        var project = await SoloAsync();
        var id = Guid.NewGuid();
        var readme = await db.LearningQuests.Where(q => q.ProjectRequirement == "readme").Select(q => q.Id).SingleAsync();
        db.QuestSubmissions.Add(new() { Id = id, GroupId = project, CreatedBySub = alice, QuestId = readme,
            OwnerKey = $"g:{project:N}", DraftText = "Kladde", Version = 1 });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var student = RequirementSubmissions(alice);
        Assert.IsType<NotFoundResult>(await student.SaveDraft(id, new(1, "Ny tekst", []), default));
        Assert.IsType<NotFoundResult>(await student.Submit(id, new(1), default));
        Assert.Equal("Kladde", (await db.QuestSubmissions.AsNoTracking().SingleAsync()).DraftText);
        Assert.Empty(await db.SubmissionRevisions.ToArrayAsync());
    }

    [Fact]
    public async Task Only_the_project_can_approve_its_submission_and_teacher_comments_preserve_the_award()
    {
        var project = await SoloAsync();
        var projects = new GroupProjectsController(db) { ControllerContext = As(alice).ControllerContext };
        var version = await db.GroupProjects.Where(p => p.Id == project).Select(p => p.Version).SingleAsync();
        var words = await db.LearningQuests.Where(q => q.ProjectRequirement == "description").Select(q => q.ProjectMinWords).SingleAsync();
        var description = string.Join(" ", Enumerable.Repeat("projekt", words!.Value));
        Assert.IsType<NoContentResult>(await projects.Edit(project, new("Solo", description, version), default));
        db.ChangeTracker.Clear();
        var id = await db.QuestSubmissions.Select(s => s.Id).SingleAsync();
        var reviewer = RequirementSubmissions(teacher);
        var receipt = Read<SubmissionView>(await reviewer.Get(id, default));
        Assert.Equal("description", receipt.ProjectRequirement);
        var revision = Assert.Single(receipt.Revisions);
        Assert.True(Assert.Single(revision.Feedback).AutomaticProjectQuest);
        foreach (var decision in new[] { "changes-requested", "approved" })
            Assert.IsType<ConflictObjectResult>(await reviewer.Feedback(id, new(revision.Id, receipt.Version, "", null, decision, []), default));

        Assert.Equal("approved", Read<SubmissionView>(await reviewer.Feedback(id,
            new(revision.Id, receipt.Version, "Flot beskrivelse", null, null, []), default)).State);
        await db.GroupProjects.Where(p => p.Id == project).ExecuteUpdateAsync(s => s.SetProperty(p => p.Archived, true));
        Assert.Empty(Read<QuestView>(await RequirementQuests(alice).Get(receipt.QuestId, default)).AllowedGroupIds!);
        var student = Read<SubmissionView>(await RequirementSubmissions(alice).Get(id, default));
        Assert.False(student.CanEdit);
        var comments = Assert.Single(student.Revisions).Feedback;
        Assert.Contains(comments, f => f.AutomaticProjectQuest && f.Decision == "approved");
        Assert.Contains(comments, f => f.TeacherSub == teacher && f.Text == "Flot beskrivelse" && f.Decision == null);
        Assert.IsType<NotFoundResult>(await RequirementSubmissions(bob).Get(id, default));
        Assert.Single(await db.QuestGoldAwards.ToArrayAsync());
    }
}
