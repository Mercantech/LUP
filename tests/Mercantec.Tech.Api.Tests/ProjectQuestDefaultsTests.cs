using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GroupProjectFlowTests
{
    private ProjectQuestSettingsController QuestSettings(Guid user) =>
        As(new ProjectQuestSettingsController(db, new(db)), user);

    [Fact]
    public async Task One_set_per_hold_and_separate_approval_per_group_including_solo()
    {
        var pair = await Create("To", aliId, majaId);
        var solo = await Create("Én", noorId);
        db.ChangeTracker.Clear();
        var rules = await db.LearningQuests.Where(q => q.HoldId == hold).ToArrayAsync();
        Assert.Equal(4, rules.Length);
        Assert.All(rules, q =>
        {
            Assert.True(q.Published);
            Assert.Equal("group", q.SubmissionMode);
            Assert.Equal("side", q.Kind);
            Assert.False(q.Required);
            Assert.False(q.ProjectVideo);
            Assert.Equal(QuestRewards.DefaultsFor("side"), (q.RewardXp, q.RewardGold));
        });
        Assert.Equal(100, Assert.Single(rules, q => q.ProjectRequirement == "readme").ProjectMinWords);
        var id = Assert.Single(rules, q => q.ProjectRequirement == "description").Id;
        async Task<ProjectQuestSummary> Save(Guid group, Guid who, int words)
        {
            var card = Value<ProjectCard>(await Projects(who).Get(group, default));
            var text = string.Join(" ", Enumerable.Repeat("temperaturmåling", words));
            Assert.IsType<NoContentResult>(await Projects(who).Edit(group, new(card.Title, text, card.Version), default));
            db.ChangeTracker.Clear();
            return Assert.Single(Value<ProjectCard>(await Projects(who).Get(group, default)).Quests, q => q.Id == id);
        }

        Assert.False((await Save(pair.Id, teacher, 35)).Completed);
        var shortText = await Save(pair.Id, ali, 29);
        Assert.False(shortText.Completed);
        Assert.Equal(29, shortText.WordCount);
        Assert.False(await db.QuestGoldAwards.AnyAsync());
        var first = await Save(pair.Id, maja, 30);
        Assert.True(first.Completed);
        Assert.Equal(2, first.ApprovedMembers.Length);
        Assert.Equal(0, first.FeedbackCount);
        Assert.Equal(first.SubmissionId, (await Save(pair.Id, ali, 31)).SubmissionId);
        Assert.Equal(2, await db.QuestGoldAwards.CountAsync());
        Assert.False(await db.QuestGoldAwards.AnyAsync(a => a.UserSub == noor));
        var last = await Save(solo.Id, noor, 32);
        Assert.True(last.Completed);
        Assert.NotEqual(first.SubmissionId, last.SubmissionId);
        Assert.Single(last.ApprovedMembers);
        Assert.Equal(3, await db.QuestGoldAwards.CountAsync());
        Assert.Equal(2, await db.SubmissionRevisions.CountAsync());
    }

    [Fact]
    public async Task Only_a_hold_manager_can_change_targets_and_disabled_rules_keep_their_ids()
    {
        var school = QuestSettings(teacher);
        var initial = Value<ProjectQuestSettings>(await school.Get(hold, default));
        Assert.Equal(new ProjectQuestOptions(), initial.Options);
        Assert.Equal(0, initial.Version);
        Assert.IsType<NotFoundResult>(await QuestSettings(ali).Get(hold, default));
        Assert.IsType<NotFoundResult>(await QuestSettings(otherTeacher).Save(hold, initial, default));
        Assert.IsType<NotFoundResult>(await school.Save(otherHold, initial, default));
        foreach (var invalid in new[] { -1, 0, 9, 2001, int.MaxValue })
            Assert.IsType<BadRequestObjectResult>(await school.Save(hold, initial with
                { Options = new(ReadmeWords: invalid) }, default));
        Assert.Empty(await db.LearningQuests.ToListAsync());
        var configured = Value<ProjectQuestSettings>(await school.Save(hold, initial with
            { Options = new(ReadmeWords: 175, Description: false, Image: false) }, default));
        Assert.Equal(1, configured.Version);
        var group = await Create("Solo", aliId);
        var originalIds = await db.LearningQuests.Select(q => q.Id).Order().ToArrayAsync();
        Assert.IsType<ConflictObjectResult>(await school.Save(hold, initial, default));
        Assert.Equal(configured, Value<ProjectQuestSettings>(await school.Get(hold, default)));
        var project = Value<ProjectCard>(await Projects(ali).Get(group.Id, default));
        Assert.Equal(2, project.Quests.Length);
        Assert.Equal(175, Assert.Single(project.Quests, q => q.ProjectRequirement == "readme").ProjectMinWords);
        var text = string.Join(' ', Enumerable.Repeat("gruppens", 40));
        Assert.IsType<NoContentResult>(await Projects(ali).Edit(group.Id, new(project.Title, text, project.Version), default));
        Assert.False(await db.QuestSubmissions.AnyAsync());
        var updated = Value<ProjectQuestSettings>(await school.Save(hold, configured with
            { Options = new(ReadmeWords: 10) }, default));
        Assert.Equal(2, updated.Version);
        Assert.Equal(originalIds, await db.LearningQuests.Select(q => q.Id).Order().ToArrayAsync());
        Assert.False(await db.QuestSubmissions.AnyAsync());
        var refreshed = Value<ProjectCard>(await Projects(ali).Get(group.Id, default));
        Assert.Equal(4, refreshed.Quests.Length);
        Assert.Equal(10, Assert.Single(refreshed.Quests, q => q.ProjectRequirement == "readme").ProjectMinWords);
        Assert.False(Assert.Single(refreshed.Quests, q => q.ProjectRequirement == "description").Completed);
    }

    [Fact]
    public async Task Existing_groups_are_repaired_once_and_archived_projects_do_not_enroll()
    {
        var group = await Create("Eksisterende", aliId);
        db.ChangeTracker.Clear();
        await db.LearningQuests.Where(q => q.ProjectRequirement != null).ExecuteDeleteAsync();
        await db.GroupProjects.Where(p => p.Id == group.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Archived, true));
        Assert.Equal(0, await ProjectQuestBackfill.RunBatchAsync(db, default));
        await db.GroupProjects.Where(p => p.Id == group.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Archived, false));
        Assert.Equal(1, await ProjectQuestBackfill.RunBatchAsync(db, default));
        Assert.Equal(0, await ProjectQuestBackfill.RunBatchAsync(db, default));
        Assert.Equal(4, await db.LearningQuests.CountAsync());
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());
    }

    [Fact]
    public async Task Restoring_a_legacy_project_after_startup_attaches_the_missing_set()
    {
        var group = await Create("Tidligere gruppe", aliId);
        db.ChangeTracker.Clear();
        await db.LearningQuests.Where(q => q.ProjectRequirement != null).ExecuteDeleteAsync();
        await db.GroupProjects.Where(p => p.Id == group.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Archived, true));
        Assert.Equal(0, await ProjectQuestBackfill.RunBatchAsync(db, default));
        var project = await db.GroupProjects.SingleAsync(p => p.Id == group.Id);
        project.Archived = false;
        await db.SaveChangesAsync();
        Assert.Equal(4, await db.LearningQuests.CountAsync());
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());
    }

    [Fact]
    public async Task Paused_hold_allows_editing_without_awards_then_resumes_on_new_work()
    {
        var group = await Create("Solo", aliId);
        var settings = new ProjectHoldSettings { HoldId = hold, TeacherSub = teacher, AutomationPaused = true };
        db.ProjectHoldSettings.Add(settings);
        await db.SaveChangesAsync();
        var student = Projects(ali);
        var project = Value<ProjectCard>(await student.Get(group.Id, default));
        Assert.True(project.AutomationPaused);
        var text = string.Join(' ', Enumerable.Repeat("beskrivelse", 32));
        Assert.IsType<NoContentResult>(await student.Edit(group.Id, new(project.Title, text, project.Version), default));
        settings.AutomationPaused = false;
        await db.SaveChangesAsync();
        Assert.IsType<NoContentResult>(await student.Edit(group.Id, new("Nyt navn", text, project.Version + 1), default));
        Assert.False(await db.QuestGoldAwards.AnyAsync());
        Assert.IsType<NoContentResult>(await student.Edit(group.Id, new("Nyt navn", text + " færdig", project.Version + 2), default));
        Assert.Single(await db.QuestGoldAwards.ToArrayAsync());
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("  ", 0)]
    [InlineData("Æbler, øer og blåbær. Mål-gruppe! 123", 5)]
    [InlineData("# Installation\nLæs [vores guide](https://eksempel.dk/ord) og se ![en lang billedtekst](x.png)", 6)]
    [InlineData("Tekst <!-- skjult\nogså skjult --> her <img alt='skjult' />", 2)]
    [InlineData("Tekst\n```cs\nusing System;\n```\nog `inline kode` tekst", 3)]
    [InlineData("Ord\n~~~md\nny tekst\n~~~\n    indrykket kode\nhttps://lup.dk/lange/navne", 1)]
    public void Shared_word_count_excludes_markdown_noise(string? text, int expected)
    {
        Assert.Equal(expected, ProjectQuestWords.Count(text));
        Assert.False(ProjectQuestWords.HasEnough(text, expected + 1));
    }
}
