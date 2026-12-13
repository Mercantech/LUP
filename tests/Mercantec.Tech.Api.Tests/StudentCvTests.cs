using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Api.Integrations.Lectio;
using Mercantec.Tech.Api.Students;
using Microsoft.Extensions.Logging.Abstractions;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class ActionCenterTests
{
    private StudentCvController Cv(Guid? sub, HttpMessageHandler? handler = null)
    {
        var client = new HttpClient(handler ?? new HttpClientHandler()) { BaseAddress = new Uri("https://collector.test/api/") };
        return new(_db, TimeProvider.System, new(client, NullLogger<LectioCollectorClient>.Instance)) { ControllerContext = Api(sub).ControllerContext };
    }

    private sealed class CvLectioStub(bool available) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("own-token", request.Headers.Authorization?.Parameter);
            var json = request.RequestUri!.AbsolutePath switch
            {
                "/api/me/student" => """{"lectioId":"123","meta":{"workplace":{"name":"Læreplads A","phone":"privat"}}}""",
                "/api/people/students/123/studieplan" => """{"elevId":"123","schoolPeriods":[{"name":"H2","startDate":"02-01-2024","endDate":"02-02-2024"}]}""",
                _ => throw new InvalidOperationException("Unexpected Lectio request")
            };
            return Task.FromResult(new HttpResponseMessage(available ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable)
            { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cv_education_uses_personal_lectio_and_only_own_lup_enrollments(bool available)
    {
        var own = new Elective { Title = "Robotter", Status = "archived" };
        own.Enrollments.Add(new() { UserSub = _student });
        var other = new Elective { Title = "Andres valgfag", Status = "open" };
        other.Enrollments.Add(new() { UserSub = _peer });
        _db.Electives.AddRange(own, other);
        _db.HoldLearningGoals.AddRange(new() { HoldId = _hold.Id, SubjectCode = "42", SubjectName = "Programmering", Number = 1 },
            new() { HoldId = Hold("Andres hold", _otherTeacher).Id, SubjectCode = "43", SubjectName = "Andres fag", Number = 1 });
        _db.StudentDirectoryDetails.Add(new() { Key = "user:" + _student, UserSub = _student, LastPassedSchoolPeriod = "H1" });
        await _db.SaveChangesAsync();
        var api = Cv(_student, new CvLectioStub(available));
        api.Request.Headers.Authorization = "Bearer own-token";
        var cv = Assert.IsType<StudentCv>(Assert.IsType<OkObjectResult>(await api.Get(default)).Value);
        Assert.Contains(cv.Education.Items, i => i.Title == "Programmering");
        Assert.Contains(cv.Education.Items, i => i.Title == "Robotter");
        Assert.Contains(cv.Education.Items, i => i.Title == "H1" && i.Detail.Contains("beståede"));
        Assert.DoesNotContain(cv.Education.Items, i => i.Title.StartsWith("Andres"));
        Assert.Equal(available, cv.Education.Items.Any(i => i.Title == "H2"));
        Assert.Equal(available, cv.Education.Items.Any(i => i.Title == "Læreplads A"));
        Assert.Equal(available, cv.Education.Notice is null);
    }

    [Fact]
    public void Cv_education_counts_overlapping_school_days_once_and_omits_future_records()
    {
        using var plan = JsonDocument.Parse("""
            {"schoolPeriods":[{"name":"H1","startDate":"01-01-2026","endDate":"05-01-2026"},
            {"name":"H2","startDate":"04-01-2026","endDate":"10-01-2026"},
            {"name":"H3","startDate":"20-01-2026","endDate":"28-01-2026"}],
            "timeline":[{"title":"Fag","bars":[{"label":"Databaser","start":"2026-01-01T00:00:00+01:00"}]}]}
            """);
        var today = new DateOnly(2026, 1, 8);
        var items = CvEducationReader.FromPlan(plan.RootElement, today);
        Assert.Contains(items, i => i.Detail.Contains("8 kalenderdage"));
        Assert.DoesNotContain(items, i => i.Title == "H3");
        Assert.Contains(items, i => i.Title == "Databaser");
        Assert.Equal("1 år og 1 måned", CvEducationDates.Duration(today.AddMonths(-13), today));
        Assert.False(CvEducationDates.Valid(null, today, today));
        Assert.False(CvEducationDates.Valid(today, today.AddDays(1), today));
    }

    [Fact]
    public async Task Cv_uses_earned_levels_game_milestones_and_the_students_recorded_work()
    {
        var group = Group(_member, _peerMember);
        var project = Quest("Spilmekanik");
        project.GameDesignSlot = 1;
        project.SubmissionMode = "group";
        var submission = Submission(project, "submitted", [_member, _peerMember], group);
        var binding = new ClassroomOrganizationBinding { Id = Guid.NewGuid(), HoldId = _hold.Id };
        _db.ClassroomAssignments.Add(new() { QuestId = project.Id, Binding = binding });
        var workspace = new ClassroomWorkspace { Id = Guid.NewGuid(), QuestId = project.Id, OwnerKey = submission.OwnerKey,
            GroupId = group.Id, SubmissionId = submission.Id, RepositoryId = 25 };
        _db.ClassroomEnrollments.Add(new() { Id = Guid.NewGuid(), UserSub = _student, QuestId = project.Id,
            Workspace = workspace, Status = "active", GitHubId = 7 });
        Revision(submission, 2, [_peerMember], _now);
        Submission(Quest("Kun min makker"), "submitted", [_peerMember]);
        Submission(Quest("Kladde"), "draft", []);
        var higher = new AccountBadge { UserSub = _student, BadgeId = "playtest", Rank = 2, Status = "earned", Evidence = "Jeg gennemførte fem spiltests." };
        _db.AccountBadges.AddRange(higher, new() { UserSub = _student, BadgeId = "playtest", Rank = 1, Status = "earned" },
            new() { UserSub = _student, BadgeId = "git", Rank = 1, Status = "pending" },
            new() { UserSub = _student, BadgeId = "sql", Rank = 1, Status = "declined" },
            new() { UserSub = _peer, BadgeId = "ui", Rank = 1, Status = "earned" });
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        for (var i = 1; i <= 100; i++)
        {
            var date = today.AddDays(-i);
            _db.WordlePuzzles.Add(new() { Date = date });
            _db.WordlePlays.Add(new() { Date = date, UserSub = _student, Status = WordleStatus.Won });
        }
        var publication = new KnowledgeCheckPublication { Id = Guid.NewGuid(), Version = new() {
            Id = Guid.NewGuid(), Title = "Versionsstyring", Quiz = new() { Id = Guid.NewGuid() } } };
        _db.KnowledgeCheckAttempts.AddRange(
            new() { Id = Guid.NewGuid(), Publication = publication, UserSub = _student, Status = "graded", SubmittedAtUtc = DateTime.UtcNow },
            new() { Id = Guid.NewGuid(), Publication = publication, UserSub = _student, Status = "graded", SubmittedAtUtc = DateTime.UtcNow.AddDays(-1) },
            new() { Id = Guid.NewGuid(), Publication = publication, UserSub = _peer });
        foreach (var owner in new[] { _student, _peer })
            _db.UploadedGames.Add(new() { Id = Guid.NewGuid(), OwnerSub = owner, RequestId = Guid.NewGuid(),
                Title = owner == _student ? "Mit spil" : "Andres spil", CreatedAtUtc = DateTime.UtcNow,
                FileAsset = new() { Id = Guid.NewGuid(), Key = Guid.NewGuid().ToString() } });
        await _db.SaveChangesAsync();

        Assert.IsType<UnauthorizedResult>(await Cv(null).Get(default));
        var cv = Assert.IsType<StudentCv>(Assert.IsType<OkObjectResult>(await Cv(_student).Get(default)).Value);
        Assert.Equal(3, cv.Work.Length);
        Assert.Contains(cv.Work, i => i.Title == "Versionsstyring" && i.Detail == "Gennemført videnstjek");
        Assert.Contains(cv.Work, i => i.Title == "Mit spil");
        Assert.Contains(cv.Work, i => i.Title == "Spilmekanik" && i.Detail == "Game Design · Gruppeaflevering" && i.GitHubWorkspaceId == workspace.Id);
        var peerCv = Assert.IsType<StudentCv>(Assert.IsType<OkObjectResult>(await Cv(_peer).Get(default)).Value);
        Assert.Null(Assert.Single(peerCv.Work, i => i.Title == "Spilmekanik").GitHubWorkspaceId);
        Assert.Equal(3, cv.Badges.Length);
        Assert.Contains(cv.Badges, b => b.Title == "Playtester · Niveau 2" && b.Evidence == higher.Evidence);
        Assert.Contains(cv.Badges, b => b.Id == "wordle-100-dage" && b.Detail.Contains("100 dage"));
    }

    [Fact]
    public async Task Cv_draft_is_private_and_detects_conflicting_saves()
    {
        var draft = new CvDraft("Ada", "ada@example.test", "Udvikler", "Praktik", ["badge-1"], new() { ["quest-2"] = "Designede brugerfladen." });
        var request = new SaveCv(_student, Guid.Empty, draft with { EducationStart = new DateOnly(2024, 8, 1), AdditionalSubjects = "Digital teknik",
            Samspil = new CvSamspil("INXP", "Jeg tænker gerne tingene igennem før et møde.", true, true) });
        Assert.IsType<ConflictResult>(await Cv(_peer).Save(request, default));
        Assert.IsType<OkObjectResult>(await Cv(_student).Save(request, default));
        Assert.IsType<ConflictResult>(await Cv(_student).Save(request, default));
        var cv = Assert.IsType<StudentCv>(Assert.IsType<OkObjectResult>(await Cv(_student).Get(default)).Value);
        Assert.Equal("Ada", cv.Draft.Name);
        Assert.Equal(request.Draft.EducationStart, cv.Draft.EducationStart);
        Assert.Equal(request.Draft.AdditionalSubjects, cv.Draft.AdditionalSubjects);
        Assert.Equal(request.Draft.Samspil, cv.Draft.Samspil);
        Assert.Equal(draft.Excluded, cv.Draft.Excluded);
        Assert.Equal(draft.Contributions, cv.Draft.Contributions);
        Assert.IsType<OkObjectResult>(await Cv(_student).Save(request with { Version = cv.Version }, default));
        var other = Assert.IsType<StudentCv>(Assert.IsType<OkObjectResult>(await Cv(_peer).Get(default)).Value);
        Assert.Equal("", other.Draft.Contact);
        Assert.Null(other.Draft.Samspil);
        Assert.Equal(Guid.Empty, other.Version);
    }

    [Fact]
    public async Task Cv_rejects_invalid_samspil_sections_and_removes_only_the_selected_text()
    {
        var api = Cv(_student);
        var draft = new CvDraft("Ada", "", "Udvikler", "", [], []);
        foreach (var section in new[] { new CvSamspil("TEST", "tekst"), new CvSamspil("INTJ", new string('a', 1001)), new CvSamspil("XXXX", null!) })
            Assert.IsType<BadRequestResult>(await api.Save(new(_student, Guid.Empty, draft with { Samspil = section }), default));

        var added = await api.Save(new(_student, Guid.Empty, draft with { Samspil = new("XXXX", "Tekst") }), default);
        var version = Assert.IsType<Guid>(Assert.IsType<OkObjectResult>(added).Value);
        Assert.IsType<OkObjectResult>(await api.Save(new(_student, version, draft), default));
        var saved = Assert.IsType<StudentCv>(Assert.IsType<OkObjectResult>(await api.Get(default)).Value);
        Assert.Null(saved.Draft.Samspil);
        Assert.Equal("Udvikler", saved.Draft.Summary);
    }
}
