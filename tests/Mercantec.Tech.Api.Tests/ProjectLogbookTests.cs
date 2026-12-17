using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Api.Notebooks;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GroupProjectFlowTests
{
    private sealed class LogClock(DateTimeOffset utc) : TimeProvider
    {
        public DateTimeOffset Utc { get; set; } = utc;
        public override DateTimeOffset GetUtcNow() => Utc;
        public DateOnly Today => NotebookPeriods.LocalDay(Utc);
    }

    private readonly LogClock logTime = new(new DateTimeOffset(2027, 3, 27, 23, 10, 0, TimeSpan.Zero));
    private ProjectLogbookController Book(Guid viewer) => As(new ProjectLogbookController(db, logTime), viewer);
    private async Task<Guid> LogProject(params Guid[] members)
    {
        var group = await Create("Værksted", members);
        var project = await db.GroupProjects.SingleAsync(g => g.Id == group.Id);
        project.StartsOn = logTime.Today.AddDays(-3);
        project.EndsOn = logTime.Today.AddDays(4);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return group.Id;
    }

    [Fact]
    public async Task Logbook_days_belong_to_individual_members_only_and_are_shared_for_reading()
    {
        var id = await LogProject(aliId, majaId);
        var today = logTime.Today;
        var view = Value<ProjectLogbook>(await Book(ali).Get(id, default));
        Assert.Equal(today.AddDays(-3), view.StartsOn);
        Assert.Equal(today.AddDays(4), view.EndsOn);
        Assert.Equal(2, view.Members.Length);
        Assert.Equal(aliId, view.MemberId);
        Assert.True(view.CanWrite);
        Assert.Empty(await db.ProjectLogEntries.ToListAsync());
        var other = Value<ProjectLogbook>(await Book(ali).Get(id, default, majaId));
        Assert.False(other.CanWrite);
        Assert.IsType<NotFoundResult>(await Book(noor).Get(id, default));
        Assert.IsType<NotFoundResult>(await Book(otherTeacher).Get(id, default));
        Assert.IsType<NotFoundResult>(await Book(ali).Get(id, default, noorId));
        var input = new SaveProjectLog(aliId, today, "Jeg har sat sensoren op.", 0);
        Assert.IsType<NotFoundResult>(await Book(maja).Save(id, input, default));
        Assert.IsType<NotFoundResult>(await Book(teacher).Save(id, input, default));
        Assert.IsType<BadRequestObjectResult>(await Book(ali).Save(id, input with { Text = "   " }, default));
        Assert.IsType<BadRequestObjectResult>(await Book(ali).Save(id, input with { Text = "123 !!!" }, default));
        Assert.IsType<BadRequestObjectResult>(await Book(ali).Save(id, input with { Text = new string('a', 10001) }, default));
        var saved = Value<ProjectLogbook>(await Book(ali).Save(id, input, default));
        Assert.True(saved.CompletedToday);
        Assert.True(saved.AwardedNow);
        Assert.False(Value<ProjectLogbook>(await Book(ali).Save(id, input, default)).AwardedNow);
        Assert.Equal(1, saved.Version);
        Assert.Equal([today], saved.CompletedDays);
        Assert.Equal([today], saved.WrittenDays);
        Assert.Equal(input.Text, Value<ProjectLogbook>(await Book(teacher).Get(id, default, aliId)).Text);
        var readOnly = Value<ProjectLogbook>(await Book(maja).Get(id, default, aliId));
        Assert.Equal(input.Text, readOnly.Text);
        Assert.False(readOnly.CanWrite);
        Assert.False(Value<ProjectLogbook>(await Book(maja).Get(id, default)).CompletedToday);
        var award = await db.QuestGoldAwards.SingleAsync();
        Assert.Equal((ali, 20, 10), (award.UserSub, award.Xp, award.Gold));
        Assert.Null(award.ClaimedAtUtc);
        Assert.IsType<NotFoundResult>(await As(new QuestRewardsController(db), maja).Claim(award.QuestId, default));
        var rewards = As(new QuestRewardsController(db), ali);
        var pending = Assert.Single(Value<QuestRewardOverviewDto>(await rewards.Me(default)).Pending);
        Assert.Equal(award.QuestId, pending.QuestId);
        Assert.Contains("Skriv logbog", pending.Title);
        Assert.DoesNotContain(input.Text, pending.Title);
        var claim = Value<QuestRewardClaimDto>(await rewards.Claim(pending.QuestId, default));
        Assert.Equal((true, 20L, AvatarEconomy.InitialGold + 10), (claim.Claimed, claim.Overview.Xp, claim.Overview.Gold));
        Assert.Equal(aliId, (await db.SubmissionParticipants.SingleAsync()).MembershipId);
        Assert.Null((await db.QuestSubmissions.SingleAsync()).GroupId);
        Assert.DoesNotContain(input.Text, (await db.SubmissionRevisions.SingleAsync()).Text);
        var second = input with { MemberId = majaId, Text = "Jeg har testet målingen." };
        Assert.True(Value<ProjectLogbook>(await Book(maja).Save(id, second, default)).CompletedToday);
        Assert.Equal(2, await db.QuestGoldAwards.CountAsync());
        Assert.Equal(2, await db.QuestSubmissions.CountAsync());
        Assert.Single(await db.LearningQuests.Where(q => q.LogbookProjectId == id).ToListAsync());
        Assert.Equal(4, await ProjectQuestDefaults.Rules(db, hold).CountAsync());
        Assert.Equal(0, await ProjectQuestBackfill.RunBatchAsync(db, default));
    }

    [Fact]
    public async Task Log_feedback_is_scoped_to_the_author_teacher_and_date_and_never_awards_a_quest()
    {
        var id = await LogProject(aliId, majaId);
        var day = logTime.Today.AddDays(-1);
        var entry = new SaveProjectLog(aliId, day, "Jeg har monteret en sensor.", 0);
        var input = new AddProjectLogFeedback(aliId, day, 1, Guid.NewGuid(), "  Kan du forklare målingen? ");
        Assert.IsType<NotFoundResult>(await Book(teacher).Feedback(id, input, default));
        var saved = Value<ProjectLogbook>(await Book(ali).Save(id, entry, default));
        Assert.False(saved.CanGiveFeedback);
        Assert.IsType<NotFoundResult>(await Book(otherTeacher).Feedback(id, input, default));
        Assert.IsType<NotFoundResult>(await Book(ali).Feedback(id, input, default));
        Assert.IsType<NotFoundResult>(await Book(teacher).Feedback(id, input with { MemberId = majaId }, default));
        Assert.IsType<BadRequestObjectResult>(await Book(teacher).Feedback(id, input with { Text = "  " }, default));
        Assert.IsType<ConflictObjectResult>(await Book(teacher).Feedback(id, input with { EntryVersion = 2 }, default));

        var response = Value<ProjectLogbook>(await Book(teacher).Feedback(id, input, default));
        Assert.True(response.CanGiveFeedback);
        Assert.False(response.CanWrite);
        Assert.Equal(entry.Text, response.Text);
        Assert.Equal(saved.Version, response.Version);
        Assert.Equal(saved.UpdatedAtUtc, response.UpdatedAtUtc);
        var message = Assert.Single(response.Feedback!);
        Assert.Equal(input.Text.Trim(), message.Text);
        Assert.Equal("Underviser", message.TeacherName);
        Assert.Equal(logTime.Utc, message.CreatedAtUtc);
        Assert.Single(Value<ProjectLogbook>(await Book(teacher).Feedback(id, input, default)).Feedback!);
        Assert.IsType<ConflictObjectResult>(await Book(teacher).Feedback(id, input with { Text = "Anden feedback" }, default));
        var own = Value<ProjectLogbook>(await Book(ali).Get(id, default, aliId, day));
        Assert.Equal(message, Assert.Single(own.Feedback!));
        Assert.Equal(day, Assert.Single(own.FeedbackDays!));
        var peer = Value<ProjectLogbook>(await Book(maja).Get(id, default, aliId, day));
        Assert.Equal(entry.Text, peer.Text);
        Assert.Empty(peer.Feedback!);
        Assert.Empty(peer.FeedbackDays!);
        Assert.Empty(Value<ProjectLogbook>(await Book(teacher).Get(id, default, aliId, day.AddDays(1))).Feedback!);
        Assert.Empty(Value<ProjectLogbook>(await Book(teacher).Get(id, default, majaId, day)).Feedback!);
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());
        Assert.Empty(await db.SubmissionRevisions.ToArrayAsync());
        var updated = Value<ProjectLogbook>(await Book(ali).Save(id, entry with { Text = "Ny måling", Version = 1 }, default));
        Assert.Equal(1, Assert.Single(updated.Feedback!).EntryVersion);
        Assert.IsType<ConflictObjectResult>(await Book(teacher).Feedback(id, input with { RequestId = Guid.NewGuid() }, default));
        await db.Hold.Where(h => h.Id == hold).ExecuteUpdateAsync(s => s.SetProperty(h => h.Archived, true));
        Assert.IsType<NotFoundResult>(await Book(teacher).Feedback(id, input, default));
        Assert.IsType<NotFoundResult>(await Book(teacher).Get(id, default));
    }

    [Fact]
    public async Task Logbook_solo_retries_corrections_and_Danish_midnight_award_once_each_date()
    {
        var id = await LogProject(aliId);
        var today = logTime.Today;
        Assert.Equal(new DateOnly(2027, 3, 28), today);
        Assert.Equal(TimeSpan.FromHours(23), ProjectLogQuests.Midnight(today.AddDays(1)) - ProjectLogQuests.Midnight(today));
        var autumn = new DateOnly(2027, 10, 31);
        Assert.Equal(TimeSpan.FromHours(25), ProjectLogQuests.Midnight(autumn.AddDays(1)) - ProjectLogQuests.Midnight(autumn));
        var api = Book(ali);
        var input = new SaveProjectLog(aliId, today, "Første indlæg", 0);
        Assert.False(Value<ProjectLogbook>(await api.Get(id, default, aliId, today.AddDays(1))).CanWrite);
        Assert.IsType<ConflictObjectResult>(await api.Save(id, input with { Date = today.AddDays(1) }, default));
        Assert.IsType<ConflictObjectResult>(await api.Save(id, input with { Date = today.AddDays(-4) }, default));
        Assert.False(Value<ProjectLogbook>(await api.Save(id, input with { Date = today.AddDays(-3) }, default)).CompletedToday);
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());
        var first = Value<ProjectLogbook>(await api.Save(id, input, default));
        Assert.Equal(1, Value<ProjectLogbook>(await api.Save(id, input, default)).Version);
        Assert.IsType<ConflictObjectResult>(await api.Save(id, input with { Text = "Udateret overskrivning" }, default));
        var update = input with { Text = "Rettet log", Version = first.Version };
        Assert.Equal(2, Value<ProjectLogbook>(await api.Save(id, update, default)).Version);
        Assert.Single(await db.QuestGoldAwards.ToArrayAsync());
        Assert.Single(await db.SubmissionRevisions.ToArrayAsync());
        logTime.Utc = new DateTimeOffset(2027, 3, 28, 22, 0, 0, TimeSpan.Zero);
        var next = Value<ProjectLogbook>(await api.Get(id, default));
        Assert.Equal(today.AddDays(1), next.Date);
        Assert.Empty(next.Text);
        Assert.False(next.CompletedToday);
        Assert.Equal("Rettet log", Value<ProjectLogbook>(await api.Get(id, default, aliId, today)).Text);
        var second = Value<ProjectLogbook>(await api.Save(id, input with { Date = next.Today, Text = "Ny dag" }, default));
        Assert.Equal([today, next.Today], second.CompletedDays);
        Assert.Equal(2, await db.QuestGoldAwards.CountAsync());
        Assert.Single(await ProjectLogQuests.Current(db, db.LearningQuests.Where(q => q.LogbookProjectId != null), next.Today).ToArrayAsync());
    }

    [Fact]
    public async Task Logbook_uses_course_then_hold_and_preserves_history_on_shortened_dates_or_group_change()
    {
        var group = await Create("Sol", aliId, majaId);
        var id = group.Id;
        var today = logTime.Today;
        var course = new TeachingCourse { Id = Guid.NewGuid(), HoldId = hold, Title = "Robotter", Published = true,
            StartsOn = today.AddDays(-7), EndsOn = today.AddDays(8) };
        db.TeachingCourses.Add(course);
        db.GroupProjectCourses.Add(new() { CourseId = course.Id, ProjectId = id });
        db.ProjectHoldSettings.Add(new() { HoldId = hold, TeacherSub = teacher, StartsOn = today.AddDays(-10), EndsOn = today.AddDays(11) });
        await db.SaveChangesAsync();
        var view = Value<ProjectLogbook>(await Book(ali).Get(id, default));
        Assert.Equal((course.StartsOn, course.EndsOn), ((DateOnly?)view.StartsOn, (DateOnly?)view.EndsOn));
        var input = new SaveProjectLog(aliId, today.AddDays(-2), "Tidligere arbejde", 0);
        Assert.IsType<OkObjectResult>(await Book(ali).Save(id, input, default));
        course.EndsOn = today.AddDays(-1);
        await db.SaveChangesAsync();
        Assert.Empty(await ProjectLogQuests.Current(db, db.LearningQuests.Where(q => q.LogbookProjectId == id), today).ToArrayAsync());
        course.Archived = true;
        await db.SaveChangesAsync();
        Assert.Equal(today.AddDays(11), Value<ProjectLogbook>(await Book(ali).Get(id, default)).EndsOn);
        await db.GroupProjects.Where(g => g.Id == id).ExecuteUpdateAsync(set => set.SetProperty(g => g.StartsOn, today));
        var previous = Value<ProjectLogbook>(await Book(ali).Get(id, default, aliId, input.Date));
        Assert.False(previous.CanWrite);
        Assert.Equal(input.Text, previous.Text);
        db.ChangeTracker.Clear();
        Assert.IsType<OkObjectResult>(await Groups().Update(hold, id, new("Sol", [majaId, noorId], group.Version), default));
        Assert.IsType<NotFoundResult>(await Book(ali).Get(id, default));
        var former = Value<ProjectLogbook>(await Book(maja).Get(id, default, aliId, input.Date));
        Assert.True(former.Members.Single(m => m.Id == aliId).Former);
        Assert.False(former.CanWrite);
        Assert.True(Value<ProjectLogbook>(await Book(noor).Get(id, default)).CanWrite);
        Assert.IsType<NotFoundResult>(await Book(noor).Save(id, input with { Date = today }, default));
    }

    [Fact]
    public async Task Personal_quests_offer_todays_logbook_before_the_first_entry_only_to_current_members()
    {
        var mine = await LogProject(aliId);
        var other = await LogProject(majaId);
        var later = await LogProject(aliId);
        var today = logTime.Today;
        await db.GroupProjects.Where(p => p.Id == later).ExecuteUpdateAsync(set =>
            set.SetProperty(p => p.StartsOn, today.AddDays(1)));
        async Task<QuestView[]> List(Guid student)
        {
            var api = As(new QuestsController(db, new(db), logTime), student);
            return Value<QuestView[]>(await api.List(hold, default)).Where(q => q.ProjectRequirement == "logbook").ToArray();
        }
        Assert.Empty(await List(noor));
        Assert.False(await db.LearningQuests.AnyAsync(q => q.LogbookProjectId != null));
        var daily = Assert.Single(await List(ali));
        Assert.Equal("daily", daily.Kind);
        Assert.Equal(today, daily.OccurrenceDate);
        Assert.Equal(mine, Assert.Single(daily.AllowedGroupIds!));
        Assert.Equal(daily.Id, Assert.Single(await List(ali)).Id);
        Assert.Single(await db.LearningQuests.Where(q => q.LogbookProjectId != null).ToListAsync());
        Assert.Equal(other, Assert.Single(Assert.Single(await List(maja)).AllowedGroupIds!));
        Assert.IsType<NotFoundResult>(await As(new QuestsController(db, new(db)), maja).Get(daily.Id, default));
        Assert.False(await db.ProjectLogEntries.AnyAsync());
        Assert.False(await db.QuestGoldAwards.AnyAsync());
        Assert.True(Value<ProjectLogbook>(await Book(ali).Save(mine,
            new(aliId, today, "Jeg har skrevet en test.", 0), default)).AwardedNow);
        Assert.Equal(daily.Id, (await db.QuestGoldAwards.SingleAsync()).QuestId);
    }

    [Fact]
    public async Task Logbook_jobs_respect_pause_project_audience_and_existing_quest_settings()
    {
        var solo = await LogProject(aliId);
        var other = await LogProject(aliId, noorId);
        db.ProjectHoldSettings.Add(new() { HoldId = hold, TeacherSub = teacher, AutomationPaused = true });
        await db.SaveChangesAsync();
        var today = logTime.Today;
        Assert.Equal(0, await ProjectLogQuests.ProvisionAsync(db, today, default));
        var input = new SaveProjectLog(aliId, today, "I dag arbejdede jeg med Git.", 0);
        var paused = Value<ProjectLogbook>(await Book(ali).Save(solo, input, default));
        Assert.True(paused.AutomationPaused);
        Assert.False(paused.CompletedToday);
        await db.ProjectHoldSettings.ExecuteUpdateAsync(set => set.SetProperty(s => s.AutomationPaused, false));
        Assert.Equal(2, await ProjectLogQuests.ProvisionAsync(db, today, default));
        Assert.Equal(0, await ProjectLogQuests.ProvisionAsync(db, today, default));
        var quest = await db.LearningQuests.SingleAsync(q => q.LogbookProjectId == solo);
        Assert.Equal("individual", quest.SubmissionMode);
        Assert.Equal("daily", quest.Kind);
        Assert.Equal(today, quest.OccurrenceDate);
        Assert.False(quest.Required);
        Assert.Equal("logbook", quest.ProjectRequirement);
        Assert.True(await new QuestAudienceAccess(db).CanReadAsync(quest, ali, default));
        Assert.False(await new QuestAudienceAccess(db).CanReadAsync(quest, noor, default));
        var detail = Value<QuestView>(await As(new QuestsController(db, new(db)), ali).Get(quest.Id, default));
        Assert.Equal([solo], detail.AllowedGroupIds!);
        var result = await new SubmissionOverviewBuilder(db).BuildAsync(hold, null, default, logTime.Utc);
        Assert.Equal(1, result.Quests.Single(q => q.QuestId == quest.Id).Progress.Expected);
        Assert.False(Value<ProjectLogbook>(await Book(ali).Save(solo, input, default)).CompletedToday);
        var changed = input with { Text = "Jeg forstår nu Git.", Version = 1 };
        Assert.True(Value<ProjectLogbook>(await Book(ali).Save(solo, changed, default)).CompletedToday);
        Assert.Single(await db.QuestGoldAwards.ToListAsync());
        var settings = Value<ProjectQuestSettings>(await QuestSettings(teacher).Get(hold, default));
        Assert.IsType<OkObjectResult>(await QuestSettings(teacher).Save(hold, settings, default));
        Assert.Equal(2, await db.LearningQuests.CountAsync(q => q.LogbookProjectId != null));
        await db.GroupProjects.Where(p => p.Id == other).ExecuteUpdateAsync(s => s.SetProperty(p => p.Archived, true));
        Assert.Equal(1, await ProjectLogQuests.ProvisionAsync(db, today.AddDays(1), default));
    }
}
