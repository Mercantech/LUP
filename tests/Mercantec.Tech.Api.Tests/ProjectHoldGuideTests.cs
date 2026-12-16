using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Integrations.Lectio;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Mercantec.Tech.Api.Tests;

public sealed class ProjectHoldGuideTests : IAsyncLifetime
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private AppDbContext db = null!;
    private readonly Guid owner = Guid.NewGuid(), colleague = Guid.NewGuid(), stranger = Guid.NewGuid();
    private readonly Guid maja = Guid.NewGuid(), ali = Guid.NewGuid(), noor = Guid.NewGuid();
    private HttpClient lectio = null!;
    private Roster roster = null!;

    public async Task InitializeAsync()
    {
        await connection.OpenAsync();
        db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        roster = new(maja, ali);
        lectio = new(roster) { BaseAddress = new Uri("https://collector.example/api/") };
    }

    public async Task DisposeAsync()
    {
        lectio.Dispose();
        await db.DisposeAsync();
        await connection.DisposeAsync();
    }

    private T As<T>(T controller, Guid user) where T : ControllerBase
    {
        List<Claim> claims = [new("sub", user.ToString())];
        if (user == owner || user == colleague || user == stranger) claims.Add(new("role", "Teacher"));
        var http = new DefaultHttpContext { User = new(new ClaimsIdentity(claims, "test")) };
        http.Request.Headers.Authorization = "Bearer fixture-token";
        controller.ControllerContext = new() { HttpContext = http };
        return controller;
    }

    private ForloebController Guide(Guid user) =>
        As(new ForloebController(db, new(lectio, NullLogger<LectioCollectorClient>.Instance)), user);

    private ProjectHoldGuide Manual() => new()
    {
        Name = "H3 med projekter", Description = "Spil", CourseTitle = "Byg et spil", Goals = "Dokumentér jeres spil",
        ClassName = "H3A", PublishCourse = true, StartsOn = new(2027, 1, 4), EndsOn = new(2027, 2, 1),
        GroupMode = "manual", TitlePattern = "Spil – {gruppe}", Video = true, PublishVideo = true, LimitToSet = true,
        VideoTitle = "Vis spillet", Xp = 80, Gold = 25, DeadlineUtc = new(2027, 1, 29, 11, 0, 0, TimeSpan.Zero),
        Pupils =
        [
            new() { Name = "Maja", UserSub = maja, Group = "Måne" },
            new() { Name = "Ali", UserSub = ali, Group = "måne " },
            new() { Name = "Noor", UserSub = noor, Group = "Sol" }
        ]
    };

    private static ForloebController.CreateForloebRequest Body(ProjectHoldGuide input) =>
        new(input.Name, input.Description, input.TemplateSlug, Setup: input);

    private static ForloebController.FromLectioRequest LectioBody(ProjectHoldGuide input) =>
        new(input.LectioKey, null, input.Name, input.Description, input.Name, input.TemplateSlug, Setup: input);

    private ProjectHoldGuide FromLectio()
    {
        var input = Manual();
        input.Lectio = true;
        input.LectioKey = "he:33";
        input.Pupils[0].LectioId = "10";
        input.Pupils[1].LectioId = "11";
        input.Pupils[2].LectioId = "12";
        input.Pupils[2].UserSub = null;
        return input;
    }

    private static T Value<T>(IActionResult result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result).Value);
    private static string Error(ObjectResult result) => JsonSerializer.SerializeToElement(result.Value).GetProperty("error").GetString()!;
    private static Guid HoldId(ObjectResult result) => JsonSerializer.SerializeToElement(result.Value,
        new JsonSerializerOptions(JsonSerializerDefaults.Web)).GetProperty("hold").GetProperty("id").GetGuid();

    [Fact]
    public async Task SoloGuideGeneratesAnonymousStableNamesWithoutOverwritingCustomNames()
    {
        var input = Manual();
        input.SubjectName = "  Spiludvikling  ";
        input.GroupMode = "solo";
        input.Pupils[0].Group = "1 · Maja";
        input.Pupils[1].Group = "";
        input.Pupils[2].Group = ProjectNames.Group(input.RequestId, 0);
        var created = HoldId(Assert.IsType<CreatedAtActionResult>((await Guide(owner).Create(Body(input), default)).Result));
        db.ChangeTracker.Clear();
        var replay = await Guide(owner).Create(Body(input), default);
        Assert.Equal(created, HoldId(Assert.IsType<OkObjectResult>(replay.Result)));
        Assert.Equal("Spiludvikling", (await db.ProjectHoldSettings.SingleAsync()).SubjectName);
        var groups = await db.LearningGroups.Include(g => g.Members).ToArrayAsync();
        Assert.Equal(3, groups.Length);
        Assert.All(groups, g => Assert.Single(g.Members));
        for (var i = 0; i < 3; i++)
            Assert.Single(groups, g => g.Name == ProjectNames.Group(input.RequestId, i));
        Assert.Equal(3, await db.GroupProjects.CountAsync(p => p.AutomaticGit && !p.GitPaused));
        Assert.Empty(await db.ProjectRepositories.ToArrayAsync());
    }

    [Fact]
    public void RandomGuideKeepsGroupAssignmentsWhenRestoringOldNumberedNames()
    {
        var input = Manual();
        input.GroupMode = "random";
        input.Pupils[0].Group = input.Pupils[1].Group = "Gruppe 1";
        input.Pupils[2].Group = "Gruppe 2";
        input.NormalizeGeneratedGroups();
        input.NormalizeGeneratedGroups();
        Assert.Equal(ProjectNames.Group(input.RequestId), input.Pupils[0].Group);
        Assert.Equal(input.Pupils[0].Group, input.Pupils[1].Group);
        Assert.Equal(ProjectNames.Group(input.RequestId, 1), input.Pupils[2].Group);
    }

    [Fact]
    public async Task ProjectQuestChoicesSurviveDraftAndReplayAndValidateBeforeCreatingAnything()
    {
        var input = Manual();
        input.Video = false;
        input.ProjectQuests = new(ReadmeWords: 2001, Image: false, Description: false);
        var invalid = await Guide(owner).Create(Body(input), default);
        Assert.Equal("invalid_readme_words", Error(Assert.IsType<BadRequestObjectResult>(invalid.Result)));
        Assert.Empty(await db.Hold.ToArrayAsync());
        Assert.Empty(await db.LearningQuests.ToArrayAsync());

        input.ProjectQuests = input.ProjectQuests with { ReadmeWords = 160 };
        Assert.Equal(1, Value<int>(await Guide(owner).Draft(input, default)));
        var restored = Value<GuideOptions>(await Guide(owner).Options(default)).Draft!;
        Assert.Equal(input.ProjectQuests, restored.ProjectQuests);
        var created = HoldId(Assert.IsType<CreatedAtActionResult>((await Guide(owner).Create(Body(restored), default)).Result));
        db.ChangeTracker.Clear();
        var replay = await Guide(owner).Create(Body(restored), default);
        Assert.Equal(created, HoldId(Assert.IsType<OkObjectResult>(replay.Result)));
        var rules = await db.LearningQuests.ToArrayAsync();
        Assert.Equal(4, rules.Length);
        Assert.Equal(160, Assert.Single(rules, q => q.ProjectRequirement == "readme").ProjectMinWords);
        Assert.Equal(["readme", "video"], rules.Where(q => q.Published).Select(q => q.ProjectRequirement).Order());
        restored.ProjectQuests = restored.ProjectQuests with { Image = true };
        Assert.IsType<ConflictObjectResult>((await Guide(owner).Create(Body(restored), default)).Result);
    }

    [Fact]
    public async Task ManualHoldPublishesTwoProjectsOneScopedVideoRuleAndReplaysWithoutDuplicates()
    {
        var input = Manual();
        var api = Guide(owner);
        var draft = Value<int>(await api.Draft(input, default));
        Assert.Equal(1, draft);
        Assert.Empty(await db.Hold.ToArrayAsync());
        var restored = Value<GuideOptions>(await api.Options(default)).Draft!;
        var response = await api.Create(Body(restored), default);
        var hold = HoldId(Assert.IsType<CreatedAtActionResult>(response.Result));
        db.ChangeTracker.Clear();
        var again = await Guide(owner).Create(Body(restored), default);
        Assert.Equal(hold, HoldId(Assert.IsType<OkObjectResult>(again.Result)));
        Assert.Empty(await db.ProjectHoldDrafts.ToArrayAsync());
        Assert.Single(await db.Hold.ToArrayAsync());
        Assert.Single(await db.Forloeb.ToArrayAsync());
        Assert.Equal(3, await db.Memberships.CountAsync());
        Assert.Equal(2, await db.LearningGroups.CountAsync());
        Assert.Equal(2, await db.Notebooks.CountAsync(n => n.ProjectId != null));
        Assert.Equal(3, await db.NotebookDocuments.CountAsync(d => d.ProjectMembershipId != null));
        var settings = await db.ProjectHoldSettings.SingleAsync();
        Assert.Equal(input.ClassName, settings.ClassName);
        var course = await db.TeachingCourses.SingleAsync();
        Assert.Equal(input.Goals, course.LearningObjectives);
        Assert.Equal(course.Id, settings.DefaultCourseId);
        Assert.Equal(2, await db.GroupProjectCourses.CountAsync(l => l.CourseId == course.Id));
        var projects = await db.GroupProjects.Include(p => p.Group).ThenInclude(g => g.Members).ToArrayAsync();
        Assert.Equal(2, projects.Length);
        var pair = Assert.Single(projects, p => p.Group.Members.Count == 2);
        var solo = Assert.Single(projects, p => p.Group.Members.Count == 1);
        Assert.Equal("Spil – Måne", pair.Title);
        Assert.Equal("Spil – Sol", solo.Title);
        Assert.Equal(input.StartsOn, solo.StartsOn);
        var video = await db.LearningQuests.SingleAsync(q => q.ProjectVideo);
        var automatic = await db.LearningQuests.Where(q => q.ProjectRequirement != null).ToArrayAsync();
        Assert.Equal(4, automatic.Length);
        Assert.False(Assert.Single(automatic, q => q.ProjectRequirement == "video").Published);
        Assert.Equal(3, automatic.Count(q => q.Published));
        Assert.True(video.ProjectVideo && video.Published);
        Assert.Equal("group", video.SubmissionMode);
        Assert.Equal((await db.LearningGroupSets.SingleAsync()).Id, video.GroupSetId);
        Assert.Equal((input.Xp, input.Gold, input.DeadlineUtc), (video.RewardXp, video.RewardGold, video.DeadlineUtc));
        Assert.True(await db.TeachingCourseResources.AnyAsync(r => r.CourseId == course.Id && r.ResourceId == video.Id && r.Kind == "quest"));
        var view = Value<QuestView>(await As(new QuestsController(db, new(db)), noor).Get(video.Id, default));
        Assert.Equal(solo.Id, Assert.Single(view.VideoGroupIds!));
        Assert.False(await new ProjectAccess(db).CanReadAsync(pair.Id, Guide(noor).User, default));
        Assert.Equal(0, roster.Requests);
        restored.Name = "Slet ikke det gamle hold";
        Assert.Equal("setup_changed", Error(Assert.IsType<ConflictObjectResult>((await Guide(owner).Create(Body(restored), default)).Result)));
        Assert.Equal(input.Name, (await db.Hold.SingleAsync()).Name);
        Assert.Equal(2, await db.GroupProjects.CountAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GroupsCreatedLaterHonorCourseChoiceAndUseTheReservedGroupSet(bool linkCourse)
    {
        var input = Manual();
        input.GroupMode = "later";
        input.LinkCourse = linkCourse;
        foreach (var pupil in input.Pupils) pupil.Group = "";
        var response = await Guide(owner).Create(Body(input), default);
        var hold = HoldId(Assert.IsType<CreatedAtActionResult>(response.Result));
        db.ChangeTracker.Clear();
        Assert.Empty(await db.GroupProjects.ToArrayAsync());
        var member = await db.Memberships.SingleAsync(m => m.UserSub == maja);
        var set = await db.LearningGroupSets.SingleAsync();
        var group = Value<LearningGroupView>(await As(new GroupsController(db, new(db)), owner)
            .Create(new(hold, "Senere", [member.Id], GroupSetId: set.Id, RequestId: Guid.NewGuid(), Repository: new(null, 0)), default));
        var project = await db.GroupProjects.SingleAsync();
        Assert.Equal(group.Id, project.Id);
        Assert.Equal("Spil – Senere", project.Title);
        Assert.Equal(linkCourse, await db.GroupProjectCourses.AnyAsync(l => l.ProjectId == project.Id));
        Assert.Equal(linkCourse, await db.TeachingCourseResources.AnyAsync(r => r.Kind == "quest"));
        var quest = await db.LearningQuests.SingleAsync(q => q.ProjectVideo);
        Assert.Equal(group.Id, Assert.Single(Value<QuestView>(
            await As(new QuestsController(db, new(db)), maja).Get(quest.Id, default)).VideoGroupIds!));
    }

    [Fact]
    public async Task LectioUsesServerRosterAndKeepsUnlinkedMembersWithoutFetchingAgainOnReplay()
    {
        var input = FromLectio();
        input.Pupils[0].Name = "Klientens navn";
        var first = await Guide(owner).CreateFromLectio(LectioBody(input), default);
        var hold = HoldId(Assert.IsType<CreatedAtActionResult>(first.Result));
        db.ChangeTracker.Clear();
        var again = await Guide(owner).CreateFromLectio(LectioBody(input), default);
        Assert.Equal(hold, HoldId(Assert.IsType<OkObjectResult>(again.Result)));
        Assert.Equal(2, roster.Requests);
        Assert.Equal(1, await db.HoldLectioSources.CountAsync());
        var memberships = await db.Memberships.ToArrayAsync();
        Assert.Equal(3, memberships.Length);
        Assert.All(memberships, member => Assert.Equal("lectio", member.Source));
        Assert.Equal("Maja", Assert.Single(memberships, m => m.UserSub == maja).DisplayName);
        var shadow = Assert.Single(memberships, m => m.UserSub == null);
        Assert.Equal("12", shadow.LectioId);
        Assert.True(await db.NotebookDocuments.AnyAsync(d => d.ProjectMembershipId == shadow.Id));
        Assert.Equal(2, await db.GroupProjects.CountAsync());
        Assert.IsType<ConflictObjectResult>((await Guide(owner).CreateFromLectio(LectioBody(FromLectio()), default)).Result);
        Assert.Equal(1, await db.Hold.CountAsync());
    }

    [Fact]
    public async Task ChangedRosterOrInvalidRuleCannotPartiallyCreateHold()
    {
        var input = FromLectio();
        input.Pupils[1].UserSub = Guid.NewGuid();
        Assert.Equal("roster_changed", Error(Assert.IsType<ConflictObjectResult>(
            (await Guide(owner).CreateFromLectio(LectioBody(input), default)).Result)));
        db.ChangeTracker.Clear();
        var manual = Manual();
        manual.Gold = 0;
        Assert.Equal("invalid_video_quest", Error(Assert.IsType<BadRequestObjectResult>(
            (await Guide(owner).Create(Body(manual), default)).Result)));
        db.ChangeTracker.Clear();
        manual = Manual();
        manual.PublishCourse = false;
        Assert.Equal("unpublished_course", Error(Assert.IsType<BadRequestObjectResult>(
            (await Guide(owner).Create(Body(manual), default)).Result)));
        db.ChangeTracker.Clear();
        Assert.Empty(await db.Hold.ToArrayAsync());
        Assert.Empty(await db.Memberships.ToArrayAsync());
        Assert.Empty(await db.GroupProjects.ToArrayAsync());
        Assert.Empty(await db.ProjectHoldSettings.ToArrayAsync());
        Assert.Empty(await db.TeachingCourses.ToArrayAsync());
    }

    [Fact]
    public async Task DraftIsPrivateVersionedAndOnlyChosenTeachersCanManage()
    {
        var input = Manual();
        db.Forloeb.Add(new Forloeb { Id = Guid.NewGuid(), Name = "Kollegaens hold", CreatedBySub = colleague });
        db.ProfileNames.Add(new() { UserSub = colleague, DisplayName = "Kollega" });
        await db.SaveChangesAsync();
        var teacher = Guide(owner);
        Assert.Equal(colleague, Assert.Single(Value<GuideOptions>(await teacher.Options(default)).Teachers).Id);
        input.Teachers.Add(colleague);
        Assert.IsType<ForbidResult>(await Guide(ali).Draft(input, default));
        Assert.IsType<ForbidResult>(await Guide(ali).Options(default));
        Assert.IsType<ForbidResult>((await Guide(ali).Create(Body(input), default)).Result);
        Assert.Equal(1, Value<int>(await teacher.Draft(input, default)));
        Assert.Null(Value<GuideOptions>(await Guide(stranger).Options(default)).Draft);
        var stale = Value<GuideOptions>(await teacher.Options(default)).Draft!;
        input.Step = 4;
        Assert.Equal(2, Value<int>(await teacher.Draft(input, default)));
        Assert.Equal("draft_changed", Error(Assert.IsType<ConflictObjectResult>(await teacher.Draft(stale, default))));
        Assert.Equal("draft_changed", Error(Assert.IsType<ConflictObjectResult>((await teacher.Create(Body(stale), default)).Result)));
        db.ChangeTracker.Clear();
        var created = Assert.IsType<CreatedAtActionResult>((await Guide(owner).Create(Body(input), default)).Result);
        var hold = HoldId(created);
        Assert.True(await new CourseAccess(db).CanManageAsync(hold, Guide(colleague).User, default));
        Assert.False(await new CourseAccess(db).CanManageAsync(hold, Guide(stranger).User, default));
        Assert.False(await new CourseAccess(db).CanManageAsync(hold, Guide(ali).User, default));
        Assert.Equal("hold_exists", Error(Assert.IsType<ConflictObjectResult>(await Guide(owner).Draft(input, default))));
    }

    private sealed class Roster(Guid maja, Guid ali) : HttpMessageHandler
    {
        internal int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            Assert.Equal("fixture-token", request.Headers.Authorization?.Parameter);
            object body = request.RequestUri!.AbsolutePath.StartsWith("/api/holds/by-lectio/", StringComparison.Ordinal)
                ? new { lectioHoldKey = "he:33", name = "H3", members = new[]
                    {
                        new { studentLectioId = "10", studentName = "Maja" },
                        new { studentLectioId = "11", studentName = "Ali" },
                        new { studentLectioId = "12", studentName = "Noor" }
                    } }
                : new { links = new[] { new { lectioId = "10", authSub = maja }, new { lectioId = "11", authSub = ali } } };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) });
        }
    }
}
