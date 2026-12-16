using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class ProjectMediaTests
{
    private async Task<Guid> EnableDefaultVideoAsync()
    {
        db.LearningQuests.Remove(await db.LearningQuests.SingleAsync(q => q.Id == quest));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return await db.LearningQuests.Where(q => q.ProjectRequirement == "video" && q.Published)
            .Select(q => q.Id).SingleAsync();
    }

    [Fact]
    public async Task Default_video_rewards_only_the_original_members_once_after_verified_conversion()
    {
        var videoQuest = await EnableDefaultVideoAsync();
        var id = Guid.NewGuid();
        var publisher = new ProjectMediaPublication(db);
        var received = Value<ProjectMediaStatus>(await Media(maja).Upload(project, id, "video", "Demo", null, Video(), default));
        Assert.Equal("received", received.State);
        await publisher.PublishAsync(project, id, default);
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());

        db.LearningGroupMembers.Remove(await db.LearningGroupMembers.SingleAsync(m => m.MembershipId == second));
        db.LearningGroupMembers.Add(new() { GroupId = project, MembershipId = third });
        await db.SaveChangesAsync();
        await ConvertAsync(id);
        await publisher.PublishAsync(project, id, default);
        await publisher.PublishAsync(project, id, default);
        Assert.Equal("ready", Value<ProjectMediaStatus>(await Media(maja).Upload(project, id, "video", "Demo", null, Video(), default)).State);
        var version = Assert.Single(Value<ProjectMediaView>(await Media(maja).List(project, default)).Versions);
        Assert.Equal(videoQuest, version.Quest?.QuestId);
        Assert.Null(Assert.Single(Value<ProjectMediaView>(await Media(bo).List(project, default)).Versions).Quest);
        var approval = await db.SubmissionFeedback.SingleAsync();
        Assert.True(approval.AutomaticProjectQuest);
        Assert.True(approval.AutomaticProjectVideo);
        var rewards = await db.QuestGoldAwards.ToArrayAsync();
        Assert.Equal(new[] { maja, ali }.Order(), rewards.Select(r => r.UserSub).Order());
        Assert.All(rewards, r => Assert.Equal(videoQuest, r.QuestId));
    }

    [Fact]
    public async Task Submission_overview_counts_active_project_members_and_preserves_receipts_after_archiving()
    {
        var videoQuest = await EnableDefaultVideoAsync();
        var overview = new SubmissionOverviewBuilder(db);
        var before = await overview.BuildAsync(hold, null, default);
        var row = before.Quests.Single(q => q.QuestId == videoQuest);
        Assert.Equal(2, row.Progress.Expected);
        Assert.DoesNotContain(row.Members, m => m.MembershipId == third);
        var id = Guid.NewGuid();
        Value<ProjectMediaStatus>(await Media(maja).Upload(project, id, "video", "Demo", null, Video(), default));
        await ConvertAsync(id);
        await new ProjectMediaPublication(db).PublishAsync(project, id, default);
        await db.GroupProjects.ExecuteUpdateAsync(set => set.SetProperty(p => p.Archived, true));

        var after = await overview.BuildAsync(hold, null, default);
        Assert.Equal(2, after.Quests.Single(q => q.QuestId == videoQuest).Progress.Approved);
        Assert.All(after.Quests.Where(q => q.QuestId != videoQuest), q => Assert.Empty(q.Members));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Paused_automation_during_conversion_or_a_custom_draft_keeps_the_video_without_a_reward(bool pause)
    {
        if (pause) await EnableDefaultVideoAsync();
        else await db.LearningQuests.Where(q => q.Id == quest).ExecuteUpdateAsync(set => set.SetProperty(q => q.Published, false));
        var id = Guid.NewGuid();
        Value<ProjectMediaStatus>(await Media(maja).Upload(project, id, "video", "Demo", null, Video(), default));
        if (pause) db.ProjectHoldSettings.Add(new() { HoldId = hold, TeacherSub = teacher, AutomationPaused = true });
        await ConvertAsync(id);
        await new ProjectMediaPublication(db).PublishAsync(project, id, default);
        Assert.Null((await db.ProjectMedia.SingleAsync()).QuestId);
        Assert.Empty(await db.SubmissionFeedback.ToArrayAsync());
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());
    }

    [Fact]
    public async Task New_covers_create_receipts_but_only_one_reward_per_member_and_no_video_notifications()
    {
        using var bitmap = new SKBitmap(8, 8);
        bitmap.Erase(SKColors.Red);
        using var image = SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 90);
        for (var i = 0; i < 2; i++)
        {
            Value<ProjectMediaStatus>(await Media(maja).Upload(project, Guid.NewGuid(), "image", "Forside", null,
                File("foto.png", png.ToArray()), default));
            if (i == 0)
            {
                var notices = await new ActionCenterNews(db).BuildAsync(ali, [new(hold, Guid.NewGuid(), "H3")], false, default);
                var notice = Assert.Single(notices, n => n.Kind == "feedback");
                Assert.Equal(project, notice.ProjectId);
                Assert.Equal("project-approved", notice.State);
                Assert.Null(notice.VideoFileId);
            }
        }
        var imageQuest = await db.LearningQuests.SingleAsync(q => q.ProjectRequirement == "image");
        Assert.Equal(2, await db.ProjectMedia.CountAsync(m => m.QuestId == imageQuest.Id));
        Assert.Equal(2, await db.QuestGoldAwards.CountAsync(r => r.QuestId == imageQuest.Id));
        Assert.Equal(2, await db.AccountBadges.CountAsync());
        Assert.Equal(imageQuest.Id, Assert.Single(Value<QuestRewardOverviewDto>(await Rewards(ali).Me(default)).Pending).QuestId);
        Assert.True(Value<QuestRewardClaimDto>(await Rewards(ali).Claim(imageQuest.Id, default)).Claimed);
        Assert.Equal(AvatarEconomy.InitialGold + imageQuest.RewardGold, (await db.AvatarProfiles.SingleAsync(p => p.UserSub == ali)).Gold);
    }

    [Fact]
    public async Task Description_checks_real_word_count_and_membership_and_late_account_links_receive_one_reward()
    {
        await db.Memberships.Where(m => m.Id == second).ExecuteUpdateAsync(set => set.SetProperty(m => m.UserSub, (Guid?)null));
        var text = string.Join(" ", Enumerable.Range(1, ProjectQuestOptions.DescriptionWords - 1).Select(i => $"projektord{i}"));
        await db.GroupProjects.Where(p => p.Id == project).ExecuteUpdateAsync(set => set.SetProperty(p => p.Description, text));
        await ProjectQuestAwards.DescriptionAsync(db, project, maja, default);
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());
        await db.GroupProjects.Where(p => p.Id == project).ExecuteUpdateAsync(set => set.SetProperty(p => p.Description, text + " konklusion"));
        await ProjectQuestAwards.DescriptionAsync(db, project, teacher, default);
        await ProjectQuestAwards.DescriptionAsync(db, project, bo, default);
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());
        await ProjectQuestAwards.DescriptionAsync(db, project, maja, default);
        await ProjectQuestAwards.DescriptionAsync(db, project, maja, default);
        var approval = await db.SubmissionFeedback.SingleAsync();
        Assert.True(approval.AutomaticProjectQuest);
        Assert.False(approval.AutomaticProjectVideo);
        Assert.Equal(maja, (await db.QuestGoldAwards.SingleAsync()).UserSub);
        Assert.Null((await db.SubmissionParticipants.SingleAsync(p => p.MembershipId == second)).UserSub);

        db.LearningGroupMembers.Remove(await db.LearningGroupMembers.SingleAsync(m => m.MembershipId == second));
        db.LearningGroupMembers.Add(new() { GroupId = project, MembershipId = third });
        await db.SaveChangesAsync();
        await db.Memberships.Where(m => m.Id == second).ExecuteUpdateAsync(set => set.SetProperty(m => m.UserSub, ali));
        db.ChangeTracker.Clear();
        var publisher = new ProjectMediaPublication(db);
        await publisher.LinkAccountsAsync(default);
        await publisher.LinkAccountsAsync(default);
        Assert.Equal(new[] { maja, ali }.Order(), (await db.QuestGoldAwards.Select(a => a.UserSub).ToArrayAsync()).Order());
        Assert.Equal(ali, (await db.SubmissionParticipants.SingleAsync(p => p.MembershipId == second)).UserSub);
        Assert.Equal(2, await db.AccountBadges.CountAsync());
    }
}
