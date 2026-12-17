using System.Security.Claims;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Api.Storage;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class ProjectMediaTests : IAsyncLifetime
{
    private readonly SqliteConnection connection = new("DataSource=:memory:");
    private AppDbContext db = null!;
    private readonly MemoryStorage storage = new();
    private readonly Guid teacher = Guid.NewGuid(), maja = Guid.NewGuid(), ali = Guid.NewGuid(), bo = Guid.NewGuid();
    private readonly Guid otherTeacher = Guid.NewGuid();
    private readonly Guid hold = Guid.NewGuid(), quest = Guid.NewGuid(), project = Guid.NewGuid();
    private readonly Guid first = Guid.NewGuid(), second = Guid.NewGuid(), third = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        await connection.OpenAsync();
        db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var group = new Hold { Id = hold, Name = "H3", Forloeb = new Forloeb { Id = Guid.NewGuid(), Name = "Game Design", CreatedBySub = teacher } };
        db.Memberships.AddRange(
            new Membership { Id = first, Hold = group, UserSub = maja, DisplayName = "Maja" },
            new Membership { Id = second, Hold = group, UserSub = ali, DisplayName = "Ali" },
            new Membership { Id = third, Hold = group, UserSub = bo, DisplayName = "Bo" });
        db.LearningQuests.Add(new() { Id = quest, HoldId = hold, Title = "Vis spillet", SubmissionMode = "group",
            Published = true, ProjectVideo = true, RewardXp = 85, RewardGold = 30 });
        await db.SaveChangesAsync();
        db.LearningGroups.Add(new() { Id = project, HoldId = hold, Name = "Stjerneskud",
            Members = [new() { MembershipId = first }, new() { MembershipId = second }] });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    public async Task DisposeAsync() { await db.DisposeAsync(); await connection.DisposeAsync(); }

    private ClaimsPrincipal User(Guid sub)
    {
        List<Claim> claims = [new("sub", sub.ToString())];
        if (sub == teacher || sub == otherTeacher) claims.Add(new(ClaimTypes.Role, "Underviser"));
        return new(new ClaimsIdentity(claims, "test"));
    }

    private T As<T>(T controller, Guid sub) where T : ControllerBase
    {
        controller.ControllerContext = new() { HttpContext = new DefaultHttpContext { User = User(sub) } };
        return controller;
    }

    private QuestRewardsController Rewards(Guid sub) => As(new QuestRewardsController(db), sub);

    private ProjectMediaController Media(Guid sub) => As(new ProjectMediaController(db, storage), sub);
    private static T Value<T>(IActionResult result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result).Value);
    private static IFormFile File(string name, byte[] bytes) => new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", name);

    // This is the converter boundary. The prefix alone must never suffice for approval.
    private static IFormFile Video() => File("demo.mp4", "\0\0\0\u0018ftypisom\0\0\0\0isom"u8.ToArray());
    private Task<IActionResult> Upload(Guid id) => Media(maja).Upload(project, id, "video", "Visning", quest, Video(), default);
    private async Task ConvertAsync(Guid id, bool ready = true)
    {
        var file = await db.ProjectMediaReceipts.Where(m => m.UploadId == id).Select(m => m.FileAssetId).SingleAsync();
        db.FilePreviews.Add(new() { FileId = file, State = ready ? "ready" : "failed", ContentType = "video/mp4",
            StorageKey = $"previews/{file:N}/verified-video.mp4", SizeBytes = 200 });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task Teacher_media_rights_are_scoped_to_the_hold_and_never_grant_student_quest_uploads()
    {
        Assert.IsType<NotFoundResult>(await Media(otherTeacher).List(project, default));
        Assert.IsType<NotFoundResult>(await Media(otherTeacher).Upload(project, Guid.NewGuid(), "image", "Foto", null, File("a.png", [1]), default));
        Assert.IsType<NotFoundResult>(await Media(otherTeacher).Upload(project, Guid.NewGuid(), "video", "Demo", null, Video(), default));
        Assert.IsType<NotFoundResult>(await Media(teacher).Upload(project, Guid.NewGuid(), "video", "Demo", quest, Video(), default));
        Assert.IsType<NotFoundResult>(await Media(teacher).Upload(project, Guid.NewGuid(), "image", "Foto", quest, File("a.png", [1]), default));
        Assert.IsType<BadRequestObjectResult>(await Media(teacher).Upload(project, Guid.NewGuid(), "image", "Foto", null, File("a.png", [1]), default));
        Assert.Empty(await db.ProjectMediaReceipts.ToArrayAsync());
    }

    [Fact]
    public async Task Teacher_video_is_viewable_but_never_submits_answers_or_completes_any_quest()
    {
        await ProjectQuestDefaults.EnsureAsync(db, hold, default);
        var media = Media(teacher);
        var id = Guid.NewGuid();
        var permissions = Value<ProjectMediaView>(await media.List(project, default));
        Assert.True(permissions.CanUploadVideo);
        Assert.False(permissions.CanUpload);
        ((ClaimsIdentity)media.User.Identity!).AddClaim(new("name", "Sofie Dahl"));
        var received = Value<ProjectMediaStatus>(await media.Upload(project, id, "video", "Eksempel", null, Video(), default));
        Assert.Equal("received", received.State);
        await ConvertAsync(id);
        await new ProjectMediaPublication(db).PublishAsync(project, id, default);
        var item = Assert.Single(Value<ProjectMediaView>(await Media(ali).List(project, default)).Versions);
        Assert.Equal("Sofie Dahl", item.Uploader);
        Assert.Equal("video", item.Kind);
        Assert.Empty(item.Participants);
        Assert.Null(item.RevisionId);
        Assert.Null(item.Quest);
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());
        Assert.Empty(await db.SubmissionRevisions.ToArrayAsync());
        Assert.True(await new FileAuthorization(db).CanReadAsync(await db.FileAssets.SingleAsync(), User(ali), default));
        Assert.Equal("ready", Value<ProjectMediaStatus>(await media.Upload(project, id, "video", "Eksempel", null, Video(), default)).State);
    }

    [Fact]
    public async Task SnapshotsParticipantsAtReceiptAndAwardsOnceAcrossReplaysVersionsAndFeedback()
    {
        var id = Guid.NewGuid();
        var received = Value<ProjectMediaStatus>(await Upload(id));
        Assert.Equal("received", received.State);
        var publisher = new ProjectMediaPublication(db);
        await publisher.PublishAsync(project, id, default);
        Assert.Empty(await db.QuestSubmissions.ToArrayAsync());
        Assert.False(await new FileAuthorization(db).CanReadAsync(await db.FileAssets.SingleAsync(), User(maja), default));
        db.LearningGroupMembers.Remove(await db.LearningGroupMembers.SingleAsync(m => m.MembershipId == second));
        db.LearningGroupMembers.Add(new() { GroupId = project, MembershipId = third });
        await db.SaveChangesAsync();
        await ConvertAsync(id);
        await publisher.PublishAsync(project, id, default);
        await publisher.PublishAsync(project, id, default);
        Assert.Equal("ready", Value<ProjectMediaStatus>(await Upload(id)).State);
        var submitted = await db.SubmissionRevisions.Include(r => r.Participants).Include(r => r.Feedback).SingleAsync();
        Assert.Equal(received.ReceivedAtUtc, submitted.SubmittedAtUtc);
        Assert.Equal(new[] { maja, ali }.Order(), submitted.Participants.Select(p => p.UserSub!.Value).Order());
        Assert.True(Assert.Single(submitted.Feedback).AutomaticProjectVideo);
        Assert.Equal(Guid.Empty, submitted.Feedback.Single().TeacherSub);
        Assert.Equal("approved", (await db.QuestSubmissions.SingleAsync()).State);
        Assert.Equal(new[] { maja, ali }.Order(), (await db.QuestGoldAwards.Select(a => a.UserSub).ToArrayAsync()).Order());
        Assert.Equal(2, await db.AccountBadges.CountAsync(b => b.BadgeId == "first-submission"));
        Assert.Null(Assert.Single(Value<ProjectMediaView>(await Media(bo).List(project, default)).Versions).Quest);
        var secondId = Guid.NewGuid();
        Value<ProjectMediaStatus>(await Upload(secondId));
        await ConvertAsync(secondId);
        await publisher.PublishAsync(project, secondId, default);
        var submission = await db.QuestSubmissions.SingleAsync();
        var latest = await db.SubmissionRevisions.SingleAsync(r => r.Number == 2);
        var reviewed = Value<SubmissionView>(await As(new SubmissionsController(db, new(db)), teacher)
            .Feedback(submission.Id, new(latest.Id, submission.Version, "Flot", null, "approved", []), default));
        Assert.Equal(2, reviewed.Revisions.Length);
        Assert.NotEqual(reviewed.Revisions[0].Files[0].Id, reviewed.Revisions[1].Files[0].Id);
        var result = Value<ProjectMediaView>(await Media(maja).List(project, default));
        Assert.Equal(2, result.Versions[0].Version);
        Assert.Equal("Flot", Assert.Single(result.Versions[0].Comments));
        Value<SubmissionView>(await As(new SubmissionsController(db, new(db)), teacher)
            .Feedback(submission.Id, new(latest.Id, reviewed.Version, "Uddyb", null, "changes-requested", []), default));
        var ownEarlierVersion = Value<SubmissionView>(await As(new SubmissionsController(db, new(db)), ali).Get(submission.Id, default));
        Assert.Equal("approved", ownEarlierVersion.State);
        Assert.Single(ownEarlierVersion.Revisions);
        Assert.Equal(3, await db.AccountBadges.CountAsync());
        Assert.Equal(3, await db.QuestGoldAwards.CountAsync());
        Assert.Empty(await db.AvatarProfiles.ToListAsync());
        var claim = Value<QuestRewardClaimDto>(await Rewards(maja).Claim(quest, default));
        Assert.True(claim.Claimed);
        Assert.Equal(85, claim.Overview.Xp);
        Assert.Equal(AvatarEconomy.InitialGold + 30, (await db.AvatarProfiles.SingleAsync(p => p.UserSub == maja)).Gold);
        Assert.Single(Value<QuestRewardOverviewDto>(await Rewards(ali).Me(default)).Pending);
        Assert.False(Value<QuestRewardClaimDto>(await Rewards(maja).Claim(quest, default)).Claimed);
        Assert.True(await new FileAuthorization(db).CanReadAsync(await db.FileAssets.SingleAsync(f =>
            f.Id == reviewed.Revisions[0].Files[0].Id), User(ali), default));
    }

    [Fact]
    public async Task InvalidCancelledAndMismatchedVideosNeverSolveQuestsAndTheCoverOnlyApprovesTheImageQuest()
    {
        Assert.IsType<NotFoundResult>(await Media(bo).List(project, default));
        Assert.IsType<NotFoundResult>(await Media(bo).Upload(project, Guid.NewGuid(), "video", "Falsk", quest, Video(), default));
        using var bitmap = new SKBitmap(8, 8);
        bitmap.Erase(SKColors.Red);
        using var image = SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 90);
        Assert.IsType<BadRequestObjectResult>(await Media(maja).Upload(project, Guid.NewGuid(), "video", "Falsk", quest,
            File("foto.mp4", png.ToArray()), default));
        var cover = Value<ProjectMediaStatus>(await Media(maja).Upload(project, Guid.NewGuid(), "image", "Rød baggrund", null,
            File("foto.png", png.ToArray()), default));
        Assert.Equal("ready", cover.State);
        var cancelled = Guid.NewGuid();
        Value<ProjectMediaStatus>(await Upload(cancelled));
        Assert.True(Value<bool>(await Media(maja).Cancel(project, cancelled, default)));
        await ConvertAsync(cancelled);
        await new ProjectMediaPublication(db).PublishAsync(project, cancelled, default);
        var invalid = Guid.NewGuid();
        Value<ProjectMediaStatus>(await Upload(invalid));
        await ConvertAsync(invalid, false);
        await new ProjectMediaPublication(db).PublishAsync(project, invalid, default);
        Assert.Equal("invalid", Value<ProjectMediaStatus>(await Upload(invalid)).State);
        Assert.True(Value<bool>(await Media(maja).Retry(project, invalid, default)));
        Assert.IsType<ConflictObjectResult>(await Media(maja).Retry(project, invalid, default));
        Assert.Equal("received", Value<ProjectMediaStatus>(await Upload(invalid)).State);
        await ConvertAsync(invalid, false);
        await new ProjectMediaPublication(db).PublishAsync(project, invalid, default);
        var other = new TeachingCourse { Id = Guid.NewGuid(), HoldId = hold, Title = "Andet", Published = true,
            Resources = [new() { ResourceId = quest, Kind = "quest" }] };
        db.TeachingCourses.Add(other);
        await db.SaveChangesAsync();
        Assert.IsType<ConflictObjectResult>(await Upload(Guid.NewGuid()));
        db.GroupProjectCourses.Add(new() { ProjectId = project, CourseId = other.Id });
        await db.SaveChangesAsync();
        var valid = Guid.NewGuid();
        Value<ProjectMediaStatus>(await Upload(valid));
        await ConvertAsync(valid);
        await db.LearningQuests.ExecuteUpdateAsync(s => s.SetProperty(q => q.Published, false));
        await new ProjectMediaPublication(db).PublishAsync(project, valid, default);
        Assert.Equal("rule_changed", Value<ProjectMediaStatus>(await Upload(valid)).State);
        Assert.Equal("image", Assert.Single(await db.ProjectMedia.ToArrayAsync()).Kind);
        Assert.False(await new FileAuthorization(db).CanReadAsync(await db.FileAssets.SingleAsync(f => f.ContentType == "image/webp"), User(bo), default));
        var imageQuest = await db.LearningQuests.SingleAsync(q => q.ProjectRequirement == "image");
        var revision = await db.SubmissionRevisions.Include(r => r.Submission).Include(r => r.Feedback).SingleAsync();
        Assert.Equal(imageQuest.Id, revision.Submission.QuestId);
        Assert.True(Assert.Single(revision.Feedback).AutomaticProjectQuest);
        Assert.False(revision.Feedback.Single().AutomaticProjectVideo);
        var awards = await db.QuestGoldAwards.ToArrayAsync();
        Assert.Equal(2, awards.Length);
        Assert.All(awards, a => Assert.Equal(imageQuest.Id, a.QuestId));
    }

    [Fact]
    public async Task AParticipantLinkedLaterGetsTheOriginalRewardExactlyOnce()
    {
        await db.Memberships.Where(m => m.Id == second).ExecuteUpdateAsync(s => s.SetProperty(m => m.UserSub, (Guid?)null));
        var id = Guid.NewGuid();
        Value<ProjectMediaStatus>(await Upload(id));
        await ConvertAsync(id);
        var publisher = new ProjectMediaPublication(db);
        await publisher.PublishAsync(project, id, default);
        Assert.Equal(1, await db.QuestGoldAwards.CountAsync());
        await db.LearningQuests.ExecuteUpdateAsync(s => s.SetProperty(q => q.RewardGold, 80));
        await db.Memberships.Where(m => m.Id == second).ExecuteUpdateAsync(s => s.SetProperty(m => m.UserSub, ali));
        await publisher.LinkAccountsAsync(default);
        await publisher.LinkAccountsAsync(default);
        Assert.Equal(2, await db.AccountBadges.CountAsync());
        Assert.Equal(30, (await db.QuestGoldAwards.SingleAsync(a => a.UserSub == ali)).Gold);
        var result = Value<ProjectMediaView>(await Media(ali).List(project, default));
        Assert.All(Assert.Single(result.Versions).Participants, p => { Assert.False(p.PendingAccount); Assert.Equal(85, p.Xp); });
    }

    [Fact]
    public async Task FullWalletDoesNotBlockVideoPublicationAndCanBeRetried()
    {
        db.AvatarProfiles.Add(new() { UserSub = ali, Gold = int.MaxValue });
        await db.SaveChangesAsync();
        var id = Guid.NewGuid();
        Value<ProjectMediaStatus>(await Upload(id));
        await ConvertAsync(id);
        await new ProjectMediaPublication(db).PublishAsync(project, id, default);
        db.ChangeTracker.Clear();
        Assert.Single(await db.ProjectMedia.ToArrayAsync());
        Assert.Equal(2, await db.AccountBadges.CountAsync());
        Assert.Equal(2, await db.QuestGoldAwards.CountAsync());
        Assert.Single(await db.QuestSubmissions.ToArrayAsync());
        Assert.IsType<ConflictObjectResult>(await Rewards(ali).Claim(quest, default));
        Assert.True(Value<QuestRewardClaimDto>(await Rewards(maja).Claim(quest, default)).Claimed);
        await db.AvatarProfiles.Where(a => a.UserSub == ali).ExecuteUpdateAsync(s => s.SetProperty(a => a.Gold, 0));
        var retry = Value<QuestRewardClaimDto>(await Rewards(ali).Claim(quest, default));
        Assert.True(retry.Claimed);
        Assert.Equal(30, retry.Overview.Gold);
        Assert.Equal(85, retry.Overview.Xp);
        Assert.Empty(retry.Overview.Pending);
    }

    [Fact]
    public async Task SingleMemberGroupCanOnlyRedeemItsChosenRuleAndReceivesANotification()
    {
        var single = Guid.NewGuid();
        var other = Guid.NewGuid();
        db.LearningGroups.Add(new() { Id = single, HoldId = hold, Name = "Solo", Members = [new() { MembershipId = third }] });
        db.LearningQuests.Add(new() { Id = other, HoldId = hold, Title = "Vis spillet", SubmissionMode = "group",
            Published = true, ProjectVideo = true, AudienceMode = "groups" });
        db.QuestAudienceGroups.Add(new() { GroupId = single, QuestId = other });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var managed = As(new ProjectVideoSettingsController(db, new(db)), teacher);
        var settings = Value<ProjectVideoSetting[]>(await managed.List(hold, default));
        Assert.Equal("Solo", Assert.Single(settings.Single(s => s.Rule.QuestId == other).Groups));
        var listing = Value<QuestView[]>(await As(new QuestsController(db, new(db)), bo).List(hold, default));
        Assert.Equal(single, Assert.Single(listing.Single(q => q.Id == other).VideoGroupIds!));
        Assert.IsType<ConflictObjectResult>(await Media(maja).Upload(project, Guid.NewGuid(), "video", "Spil", other, Video(), default));
        Assert.IsType<ConflictObjectResult>(await Media(bo).Upload(single, Guid.NewGuid(), "video", "Spil", null, Video(), default));
        var id = Guid.NewGuid();
        Value<ProjectMediaStatus>(await Media(bo).Upload(single, id, "video", "Spil", other, Video(), default));
        await ConvertAsync(id);
        await new ProjectMediaPublication(db).PublishAsync(single, id, default);
        Assert.Equal(other, (await db.QuestGoldAwards.SingleAsync()).QuestId);
        Assert.Equal(bo, (await db.SubmissionParticipants.SingleAsync()).UserSub);
        var notices = await new ActionCenterNews(db).BuildAsync(bo, [new(hold, Guid.NewGuid(), "H3")], false, default);
        var notice = Assert.Single(notices, n => n.Kind == "feedback");
        Assert.Equal(single, notice.ProjectId);
        Assert.Equal("video-approved", notice.State);
        Assert.Equal((await db.ProjectMedia.SingleAsync()).FileAssetId, notice.VideoFileId);
    }

    [Fact]
    public async Task PartialStorageAndUnverifiedPreviewsNeverPublishOrIssueRewards()
    {
        storage.Truncate = true;
        Assert.IsType<BadRequestObjectResult>(await Upload(Guid.NewGuid()));
        Assert.Empty(await db.ProjectMediaReceipts.ToArrayAsync());
        Assert.Empty(await db.FileAssets.ToArrayAsync());
        storage.Truncate = false;
        var id = Guid.NewGuid();
        Value<ProjectMediaStatus>(await Upload(id));
        await ConvertAsync(id);
        await db.FilePreviews.ExecuteUpdateAsync(s => s.SetProperty(p => p.StorageKey, "preview.mp4"));
        await new ProjectMediaPublication(db).PublishAsync(project, id, default);
        Assert.Equal("invalid", (await db.ProjectMediaReceipts.SingleAsync()).State);
        var asset = await db.FileAssets.SingleAsync();
        foreach (var user in new[] { maja, ali, bo, teacher })
            Assert.False(await new FileAuthorization(db).CanReadAsync(asset, User(user), default));
        Assert.Empty(await db.ProjectMedia.ToArrayAsync());
        Assert.Empty(await db.SubmissionRevisions.ToArrayAsync());
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());
        Assert.True(Value<bool>(await Media(maja).Retry(project, id, default)));
        await ConvertAsync(id);
        await new ProjectMediaPublication(db).PublishAsync(project, id, default);
        Assert.Single(await db.ProjectMedia.ToArrayAsync());
        Assert.True(await new FileAuthorization(db).CanReadAsync(asset, User(teacher), default));
        Assert.True(await new FileAuthorization(db).CanReadAsync(asset, User(ali), default));
        Assert.False(await new FileAuthorization(db).CanReadAsync(asset, User(bo), default));
        await db.GroupProjects.ExecuteUpdateAsync(s => s.SetProperty(p => p.Archived, true));
        Assert.IsType<NotFoundResult>(await Media(teacher).List(project, default));
        Assert.True(await new FileAuthorization(db).CanReadAsync(asset, User(teacher), default));
        Assert.True(await new FileAuthorization(db).CanReadAsync(asset, User(ali), default));
        Assert.False(await new FileAuthorization(db).CanReadAsync(asset, User(bo), default));
    }

    private sealed class MemoryStorage : IObjectStorage
    {
        public bool Truncate { get; set; }
        public bool IsConfigured => true;
        public string Bucket => "test";
        public async Task<ObjectPutResult> PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default)
        {
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken);
            return new(key, Bucket, contentType, Truncate ? buffer.Length - 1 : buffer.Length);
        }
        public Task<ObjectGetResult?> GetAsync(string key, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Uri?> GetPresignedGetUrlAsync(string key, TimeSpan expiry, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
