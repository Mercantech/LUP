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
using Microsoft.Extensions.Caching.Memory;

namespace Mercantec.Tech.Api.Tests;

public sealed class ForloebLectioImportTests
{
    [Fact]
    public async Task Attaching_adds_a_source_to_the_existing_hold_and_skips_both_kinds_of_roster_duplicates()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var teacher = Guid.NewGuid();
        var alreadyLinked = Guid.NewGuid();
        var newAccount = Guid.NewGuid();
        var course = new Forloeb { Id = Guid.NewGuid(), Name = "Mit hold", CreatedBySub = teacher };
        var hold = new Hold { Id = Guid.NewGuid(), Name = course.Name, Forloeb = course, LectioHoldKey = "he:1" };
        db.Hold.Add(hold);
        db.Memberships.AddRange(
            new Membership { Id = Guid.NewGuid(), HoldId = hold.Id, LectioId = "11", DisplayName = "Manuelt navn", Source = "manual" },
            new Membership { Id = Guid.NewGuid(), HoldId = hold.Id, UserSub = alreadyLinked, Source = "manual" });
        await db.SaveChangesAsync();

        using var collector = new HttpClient(new Collector(_ => Task.FromResult<object>(new
        {
            hold = new { lectioHoldKey = "he:2", name = "Ekstra hold", members = new[]
            {
                new { studentLectioId = "11", studentName = "Samme Lectio-id" },
                new { studentLectioId = "12", studentName = "Samme konto" },
                new { studentLectioId = "13", studentName = "Ny elev" },
                new { studentLectioId = "13", studentName = "Gentaget elev" }
            }}
        }), new { links = new[] { new { lectioId = "12", authSub = alreadyLinked }, new { lectioId = "13", authSub = newAccount } } }))
        { BaseAddress = new Uri("https://collector.example/api/") };
        var request = new ForloebController.AttachLectioRequest("he:2");
        Assert.IsType<NotFoundResult>(await Controller(db, collector, Guid.NewGuid()).AttachLectio(course.Id, request, default));
        var editor = Controller(db, collector, teacher);
        var result = Assert.IsType<OkObjectResult>(await editor.AttachLectio(course.Id, request, default));
        Assert.Equal(1, JsonSerializer.SerializeToElement(result.Value).GetProperty("added").GetInt32());
        Assert.IsType<ConflictObjectResult>(await editor.AttachLectio(course.Id, request, default));
        Assert.Single(await db.Hold.ToArrayAsync());
        Assert.Equal("he:2", (await db.HoldLectioSources.SingleAsync()).LectioHoldKey);
        var roster = await db.Memberships.ToArrayAsync();
        Assert.Equal(3, roster.Length);
        Assert.Equal("Manuelt navn", Assert.Single(roster, member => member.LectioId == "11").DisplayName);
        Assert.Equal(newAccount, Assert.Single(roster, member => member.LectioId == "13").UserSub);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Concurrent_import_preserves_the_winner_and_only_links_to_an_accessible_hold(bool canAccessWinner)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var teacherId = Guid.NewGuid();
        var winnerId = Guid.NewGuid();
        const string holdKey = "h2-pro";

        using var collector = new HttpClient(new Collector(async ct =>
        {
            await using var otherRequest = new AppDbContext(options);
            var hold = new Hold
            {
                Id = Guid.NewGuid(),
                Name = "Programmering",
                LectioHoldKey = holdKey,
                Forloeb = new Forloeb { Id = winnerId, Name = "Programmering", CreatedBySub = canAccessWinner ? teacherId : Guid.NewGuid() }
            };
            hold.LectioSources.Add(new HoldLectioSource { Id = Guid.NewGuid(), LectioHoldKey = holdKey });
            otherRequest.Hold.Add(hold);
            await otherRequest.SaveChangesAsync(ct);
            return new
            {
                name = "Programmering",
                members = new[] { new { studentLectioId = "1", studentName = "Ada" } }
            };
        })) { BaseAddress = new Uri("https://collector.example/api/") };
        var controller = Controller(db, collector, teacherId);

        var result = await controller.CreateFromLectio(new(holdKey, null, "Andet forsøg", null), default);

        var conflict = Assert.IsType<ConflictObjectResult>(result.Result);
        var json = JsonSerializer.SerializeToElement(conflict.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal("already_imported", json.GetProperty("error").GetString());
        var links = json.GetProperty("conflicts").EnumerateArray();
        if (canAccessWinner)
            Assert.Equal(winnerId, Assert.Single(links).GetProperty("forloebId").GetGuid());
        else
            Assert.Empty(links);
        Assert.Equal(winnerId, (await db.Forloeb.SingleAsync()).Id);
        Assert.Single(await db.Hold.ToArrayAsync());
        Assert.Single(await db.HoldLectioSources.ToArrayAsync());
        Assert.Empty(await db.Memberships.ToArrayAsync());
    }

    [Fact]
    public async Task Import_requires_a_roster_and_deduplicates_the_collectors_canonical_hold_key()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var payloads = new Queue<object>([
            new { name = "Programmering" },
            new { lectioHoldKey = "sd:123", name = "Programmering", members = Array.Empty<object>() },
            new { lectioHoldKey = "sd:123", name = "Programmering", members = Array.Empty<object>() }
        ]);
        using var collector = new HttpClient(new Collector(_ => Task.FromResult(payloads.Dequeue())))
        {
            BaseAddress = new Uri("https://collector.example/api/")
        };
        var controller = Controller(db, collector, Guid.NewGuid());
        var request = new ForloebController.FromLectioRequest("123", null, null, null, HoldName: "H2 programmering");

        var invalidName = await controller.CreateFromLectio(request with { HoldName = new string('x', 201) }, default);
        Assert.IsType<BadRequestObjectResult>(invalidName.Result);

        var malformed = await controller.CreateFromLectio(request, default);
        Assert.Equal(StatusCodes.Status502BadGateway, Assert.IsType<ObjectResult>(malformed.Result).StatusCode);
        Assert.Empty(await db.Forloeb.ToArrayAsync());

        var emptyRoster = await controller.CreateFromLectio(request, default);
        Assert.IsType<CreatedAtActionResult>(emptyRoster.Result);
        Assert.Equal("sd:123", (await db.HoldLectioSources.SingleAsync()).LectioHoldKey);
        Assert.Equal("H2 programmering", (await db.Hold.SingleAsync()).Name);
        Assert.Empty(await db.Memberships.ToArrayAsync());

        var alias = await controller.CreateFromLectio(request, default);
        Assert.IsType<ConflictObjectResult>(alias.Result);
        var caseVariant = await controller.CreateFromLectio(request with { LectioHoldKey = "SD:123" }, default);
        Assert.IsType<ConflictObjectResult>(caseVariant.Result);
        Assert.Single(await db.Forloeb.ToArrayAsync());
        Assert.Empty(payloads);
    }

    [Fact]
    public async Task Manual_main_template_imports_the_selected_period_and_seeds_an_editable_draft()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var client = GoalSource(
            ("16471", 12), ("17681", 28), ("16476", 19), ("16474", 24),
            ("17678", 9), ("16856", 11), ("16854", 4), ("22253", 5));
        using var collector = new HttpClient();
        var controller = Controller(db, collector, Guid.NewGuid(), new(client, cache));

        var response = await controller.Create(new(null, null, "h1"), default);

        Assert.IsType<CreatedAtActionResult>(response.Result);
        var hold = await db.Hold.Include(h => h.Forloeb).SingleAsync();
        Assert.Equal("h1", hold.TemplateSlug);
        Assert.Equal("Hovedforløb 1", hold.Name);
        Assert.NotEmpty(hold.Forloeb.Description!);
        var goals = await db.HoldLearningGoals.Where(goal => goal.HoldId == hold.Id).ToArrayAsync();
        Assert.Equal(7, goals.Select(goal => goal.SubjectCode).Distinct().Count());
        Assert.Equal(73, goals.Length);
        Assert.Equal([.. Enumerable.Range(1, 13), 17], goals.Where(goal => goal.SubjectCode == "16474")
            .Select(goal => goal.Number).Order().ToArray());
        Assert.All(goals, goal => Assert.Equal(29334, goal.SourceVersion));
        var draft = await db.TeachingCourses.SingleAsync();
        Assert.Equal(hold.Id, draft.HoldId);
        Assert.False(draft.Published);
        Assert.Contains("Niche Markedsplads", draft.Description);
        Assert.Contains("C#", draft.LearningObjectives);
    }

    [Fact]
    public async Task Lectio_elective_template_saves_roster_goals_and_draft_without_duplicates_on_retry()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var client = GoalSource(("20738", 7), ("22253", 5));
        using var collector = new HttpClient(new Collector(_ => Task.FromResult<object>(new
        {
            name = "Valgfag efterår",
            members = new[] { new { studentLectioId = "1", studentName = "Ada" } }
        }))) { BaseAddress = new Uri("https://collector.example/api/") };
        var controller = Controller(db, collector, Guid.NewGuid(), new(client, cache));
        var request = new ForloebController.FromLectioRequest("elective-1", null, null, null,
            HoldName: "Mit valgfag", TemplateSlug: "deploy-or-die");

        Assert.IsType<CreatedAtActionResult>((await controller.CreateFromLectio(request, default)).Result);
        Assert.IsType<ConflictObjectResult>((await controller.CreateFromLectio(request, default)).Result);

        var hold = await db.Hold.SingleAsync();
        Assert.Equal("Mit valgfag", hold.Name);
        Assert.Equal("deploy-or-die", hold.TemplateSlug);
        Assert.Equal("Ada", (await db.Memberships.SingleAsync()).DisplayName);
        Assert.Equal(12, await db.HoldLearningGoals.CountAsync(goal => goal.HoldId == hold.Id));
        Assert.False((await db.TeachingCourses.SingleAsync()).Published);
    }

    [Fact]
    public async Task Missing_template_goals_fail_before_saving_and_custom_holds_still_work()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var client = GoalSource(("17348", 7));
        using var collector = new HttpClient();
        var controller = Controller(db, collector, Guid.NewGuid(), new(client, cache));

        Assert.IsType<BadRequestObjectResult>((await controller.Create(new("Ukendt", null, "h7"), default)).Result);
        var failure = await controller.Create(new("Ufuldstændig", null, "machine-learning"), default);
        Assert.Equal(503, Assert.IsType<ObjectResult>(failure.Result).StatusCode);
        Assert.Empty(await db.Forloeb.ToArrayAsync());
        Assert.Empty(await db.Hold.ToArrayAsync());

        Assert.IsType<CreatedAtActionResult>((await controller.Create(new("Workshop", "Egen beskrivelse"), default)).Result);
        var hold = await db.Hold.Include(h => h.Forloeb).SingleAsync();
        Assert.Null(hold.TemplateSlug);
        Assert.Equal("Egen beskrivelse", hold.Forloeb.Description);
        Assert.Empty(await db.HoldLearningGoals.ToArrayAsync());
        Assert.Empty(await db.TeachingCourses.ToArrayAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Assigning_a_plan_to_an_existing_hold_merges_goals_and_keeps_its_work(bool hasCourse)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var client = GoalSource(("20738", 7), ("22253", 5));
        using var collector = new HttpClient();
        var teacherId = Guid.NewGuid();
        var creator = Controller(db, collector, teacherId);
        Assert.IsType<CreatedAtActionResult>((await creator.Create(new("Mit hold", "Egen beskrivelse"), default)).Result);
        var hold = await db.Hold.AsNoTracking().Include(h => h.Forloeb).SingleAsync();
        var memberId = Guid.NewGuid();
        db.Memberships.Add(new Membership { Id = memberId, HoldId = hold.Id, DisplayName = "Ada" });
        db.HoldLearningGoals.AddRange(
            new HoldLearningGoal { HoldId = hold.Id, SubjectCode = "20738", SubjectName = "Netværk", SourceVersion = 29334,
                EffectiveDate = "01-08-2026", Number = 1, Text = "Mål allerede på holdet" },
            new HoldLearningGoal { HoldId = hold.Id, SubjectCode = "16471", SubjectName = "Introduktion", SourceVersion = 29334,
                EffectiveDate = "01-08-2026", Number = 2, Text = "Mål fra et andet fag" });
        if (hasCourse)
            db.TeachingCourses.Add(new TeachingCourse { Id = Guid.NewGuid(), HoldId = hold.Id,
                Title = "Mit undervisningsforløb", Published = true, LearningObjectives = "Mit eget læringsmål" });
        await db.SaveChangesAsync();

        var source = new MaalpindeClient(client, cache);
        var endpoint = new HoldsController(db, source) { ControllerContext = creator.ControllerContext };
        var otherTeacher = new HoldsController(db, source)
        {
            ControllerContext = Controller(db, collector, Guid.NewGuid()).ControllerContext
        };
        var template = new UpdateHoldTemplate("deploy-or-die");

        Assert.IsType<NotFoundResult>(await otherTeacher.SetTemplate(hold.Id, template, default));
        Assert.IsType<BadRequestObjectResult>(await endpoint.SetTemplate(hold.Id, new("h7"), default));
        var result = Assert.IsType<OkObjectResult>(await endpoint.SetTemplate(hold.Id, template, default));
        Assert.Equal(new HoldTemplateUpdateResult(11, !hasCourse), result.Value);

        var retry = Assert.IsType<OkObjectResult>(await endpoint.SetTemplate(hold.Id, template, default));
        Assert.Equal(new HoldTemplateUpdateResult(0, false), retry.Value);
        Assert.Equal(503, Assert.IsType<ObjectResult>(
            await endpoint.SetTemplate(hold.Id, new("machine-learning"), default)).StatusCode);

        var updated = await db.Hold.AsNoTracking().Include(h => h.Forloeb).SingleAsync();
        Assert.Equal("deploy-or-die", updated.TemplateSlug);
        Assert.Equal("Mit hold", updated.Name);
        Assert.Equal("Egen beskrivelse", updated.Forloeb.Description);
        Assert.Equal(memberId, (await db.Memberships.SingleAsync()).Id);
        Assert.Equal(13, await db.HoldLearningGoals.CountAsync());
        Assert.Contains(await db.HoldLearningGoals.ToArrayAsync(), goal => goal.Text == "Mål allerede på holdet");
        Assert.Contains(await db.HoldLearningGoals.ToArrayAsync(), goal => goal.SubjectCode == "16471");
        var course = await db.TeachingCourses.SingleAsync();
        Assert.Equal(hasCourse, course.Published);
        if (hasCourse)
            Assert.Equal("Mit eget læringsmål", course.LearningObjectives);
        else
            Assert.NotEmpty(course.LearningObjectives);

        Assert.IsType<OkObjectResult>(await endpoint.SetTemplate(hold.Id, new(null), default));
        Assert.Null(await db.Hold.Select(h => h.TemplateSlug).SingleAsync());
        Assert.Equal(13, await db.HoldLearningGoals.CountAsync());
        Assert.Equal(course.Id, (await db.TeachingCourses.SingleAsync()).Id);
    }

    [Theory]
    [InlineData(false, "h6")]
    [InlineData(true, "h6")]
    [InlineData(false, "deploy-or-die")]
    [InlineData(true, "deploy-or-die")]
    public async Task Opting_in_copies_only_the_selected_plans_quest_drafts(bool fromLectio, string slug)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var source = GoalSource(("16878", 5), ("6279", 3), ("20738", 7), ("22253", 5));
        using var collector = new HttpClient(new Collector(_ => Task.FromResult<object>(new
        {
            name = "H6",
            members = new[] { new { studentLectioId = "1", studentName = "Ada" } }
        }))) { BaseAddress = new Uri("https://collector.example/api/") };
        var controller = Controller(db, collector, Guid.NewGuid(), new(source, cache));
        var catalog = new StandardQuestsController(db) { ControllerContext = controller.ControllerContext };
        var standard = new SaveStandardQuest("Præsentér dit projekt", "Brug en kort demonstration.", "group", "side",
            Required: false, PlanSlugs: ["h6", "deploy-or-die"], RewardXp: 150, RewardGold: 40);
        var saved = Assert.IsType<StandardQuestView>(Assert.IsType<OkObjectResult>(await catalog.Create(null, standard, default)).Value);
        Assert.IsType<OkObjectResult>(await catalog.Create("h1", new("H1 quest", "Kun til H1"), default));

        Assert.IsType<BadRequestObjectResult>((await controller.Create(new("Workshop", null,
            IncludeStandardQuests: true), default)).Result);
        var result = fromLectio
            ? await controller.CreateFromLectio(new("h6/pro", null, "Hold med quests", null,
                HoldName: "Hold med quests", TemplateSlug: slug, IncludeStandardQuests: true), default)
            : await controller.Create(new("Hold med quests", null, slug, IncludeStandardQuests: true), default);
        Assert.IsType<CreatedAtActionResult>(result.Result);
        Assert.IsType<CreatedAtActionResult>((await controller.Create(new("Hold uden quests", null, slug), default)).Result);

        var draft = await db.LearningQuests.AsNoTracking().SingleAsync();
        Assert.NotEqual(saved.Id, draft.Id);
        Assert.Equal(saved.Id, draft.StandardQuestId);
        Assert.Equal(await db.Hold.Where(h => h.Name == "Hold med quests").Select(h => h.Id).SingleAsync(), draft.HoldId);
        Assert.Equal(standard.Title, draft.Title);
        Assert.Equal(standard.Description, draft.Description);
        Assert.Equal("group", draft.SubmissionMode);
        Assert.Equal("side", draft.Kind);
        Assert.Equal(150, draft.RewardXp);
        Assert.Equal(40, draft.RewardGold);
        Assert.False(draft.Required);
        Assert.False(draft.Published);
        Assert.Null(draft.DeadlineUtc);
        Assert.Null(draft.GroupSetId);
        Assert.Equal("hold", draft.AudienceMode);
        Assert.Equal(fromLectio ? 1 : 0, await db.Memberships.CountAsync());
        Assert.IsType<NoContentResult>(await catalog.Delete(null, saved.Id, saved.Version, default));
        Assert.Equal(draft.Title, await db.LearningQuests.Select(q => q.Title).SingleAsync());
    }

    [Fact]
    public async Task The_standard_quest_catalog_checks_teacher_role_plan_and_version()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        using var collector = new HttpClient();
        var teacher = new StandardQuestsController(db) { ControllerContext = Controller(db, collector, Guid.NewGuid()).ControllerContext };
        var student = new StandardQuestsController(db)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", Guid.NewGuid().ToString()), new Claim("role", "Elev")], "test"))
            } }
        };
        var input = new SaveStandardQuest("Mit projekt", "Byg et produkt", Kind: "side");
        Assert.IsType<ForbidResult>(await student.Create("h2", input, default));
        Assert.IsType<ForbidResult>(await student.List("h2", default));
        Assert.IsType<NotFoundResult>(await teacher.Create("h7", input, default));
        Assert.IsType<BadRequestObjectResult>(await teacher.Create(null, input, default));
        Assert.IsType<BadRequestObjectResult>(await teacher.Create("h2", input with { RewardGold = 0 }, default));
        Assert.IsType<BadRequestObjectResult>(await teacher.Create(null, input with { PlanSlugs = ["h2", "h7"] }, default));
        Assert.IsType<BadRequestObjectResult>(await teacher.Create("h2", input with { SubmissionMode = "forkert" }, default));

        var row = Assert.IsType<StandardQuestView>(Assert.IsType<OkObjectResult>(await teacher.Create("H2", input, default)).Value);
        Assert.IsType<NotFoundResult>(await teacher.Update("h3", row.Id, input with { Version = row.Version }, default));
        Assert.IsType<ConflictObjectResult>(await teacher.Update("h2", row.Id, input, default));
        Assert.Equal(["h2"], row.PlanSlugs ?? []);
        Assert.Equal(40, row.RewardXp);
        Assert.Equal(20, row.RewardGold);
        var edit = input with { Title = "Nyt projekt", Version = row.Version, PlanSlugs = ["H2", "game-design", "h2"] };
        var updated = Assert.IsType<StandardQuestView>(Assert.IsType<OkObjectResult>(await teacher.Update("h2", row.Id, edit, default)).Value);
        Assert.Equal(row.Version + 1, updated.Version);
        Assert.Equal(edit.Title, Assert.Single(Assert.IsType<StandardQuestView[]>(
            Assert.IsType<OkObjectResult>(await teacher.List("h2", default)).Value)).Title);
        Assert.Equal(["game-design", "h2"], updated.PlanSlugs ?? []);
        var elective = Assert.Single(Assert.IsType<StandardQuestView[]>(
            Assert.IsType<OkObjectResult>(await teacher.List("game-design", default)).Value));
        Assert.Equal(row.Id, elective.Id);
        Assert.Single(Assert.IsType<StandardQuestView[]>(Assert.IsType<OkObjectResult>(await teacher.List(null, default)).Value));
        Assert.IsType<ConflictObjectResult>(await teacher.Delete("h2", row.Id, row.Version, default));
        Assert.IsType<ConflictObjectResult>(await teacher.Delete("h2", row.Id, updated.Version, default));
        Assert.IsType<ConflictObjectResult>(
            await teacher.Update("h2", row.Id, input with { Version = updated.Version }, default));
        var movedEdit = edit with { Version = updated.Version, Kind = "daily", PlanSlugs = ["game-design"] };
        var moved = Assert.IsType<StandardQuestView>(Assert.IsType<OkObjectResult>(await teacher.Update(null, row.Id, movedEdit, default)).Value);
        Assert.Empty(Assert.IsType<StandardQuestView[]>(Assert.IsType<OkObjectResult>(await teacher.List("h2", default)).Value));
        Assert.Equal(40, moved.RewardXp);
        Assert.Equal(20, moved.RewardGold);
        Assert.IsType<NoContentResult>(await teacher.Delete(null, row.Id, moved.Version, default));
        Assert.Empty(await db.StandardQuests.ToArrayAsync());
    }

    private static HttpClient GoalSource(params (string Code, int Count)[] entries) =>
        new(new GoalApi(new MaalpindeCatalog(29334, "01-08-2026", entries.Select(entry =>
            new MaalpindeSubject(entry.Code, "Fag " + entry.Code, Enumerable.Range(1, entry.Count)
                .Select(number => new Maalpind(number, "Mål " + number)).ToArray())).ToArray())))
        {
            BaseAddress = new Uri("https://goals.example/api/")
        };

    private sealed class GoalApi(MaalpindeCatalog catalog) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(catalog) });
    }

    private static ForloebController Controller(AppDbContext db, HttpClient collector, Guid teacherId,
        MaalpindeClient? goals = null)
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("sub", teacherId.ToString()), new Claim("role", "Teacher")], "test"))
        };
        http.Request.Headers.Authorization = "Bearer fixture-token";
        return new ForloebController(db, new LectioCollectorClient(collector, NullLogger<LectioCollectorClient>.Instance), goals)
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
    }

    private sealed class Collector(Func<CancellationToken, Task<object>> loadRoster, object? authLinks = null) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("fixture-token", request.Headers.Authorization?.Parameter);
            if (request.RequestUri!.AbsolutePath.StartsWith("/api/holds/by-lectio/", StringComparison.Ordinal))
            {
                return new(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(await loadRoster(ct))
                };
            }
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(authLinks ?? new { links = Array.Empty<object>() }) };
        }
    }
}
