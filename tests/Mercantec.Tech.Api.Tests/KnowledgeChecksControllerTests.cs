using System.Security.Claims;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed class KnowledgeChecksControllerTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly Guid _teacher = Guid.NewGuid(), _otherTeacher = Guid.NewGuid(), _student = Guid.NewGuid(),
        _peer = Guid.NewGuid(), _outsider = Guid.NewGuid();
    private Guid _hold;
    private AppDbContext _db = null!;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        _db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        await _db.Database.EnsureCreatedAsync();
        var hold = new Hold { Id = Guid.NewGuid(), Name = "GF2", Forloeb = new Forloeb
        {
            Id = Guid.NewGuid(), Name = "Programmering", CreatedBySub = _teacher
        } };
        _hold = hold.Id;
        _db.Memberships.AddRange(
            new Membership { Id = Guid.NewGuid(), Hold = hold, UserSub = _student, DisplayName = "Sofie" },
            new Membership { Id = Guid.NewGuid(), Hold = hold, UserSub = _peer, DisplayName = "Jens" });
        await _db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task FreePracticeIsPrivateAndHoldPublicationRequiresMembership()
    {
        var question = Choice();
        var teacher = As(_teacher, true);
        var draft = Read<KnowledgeCheckDraftView>(await teacher.Create(Draft(question), default));
        var free = Read<KnowledgeCheckPublicationView>(await teacher.Publish(draft.Id, new(null, null, "after-submit"), default));
        var assigned = Read<KnowledgeCheckPublicationView>(await teacher.Publish(draft.Id, new(_hold, 1, "manual"), default));

        Assert.IsType<UnauthorizedResult>(await As(null).List(default));
        Assert.Empty(Read<KnowledgeCheckIndex>(await As(_student).List(default)).Owned);
        Assert.IsType<ForbidResult>(await As(_student).GetDraft(draft.Id, default));
        Assert.IsType<NotFoundResult>(await As(_otherTeacher, true).GetDraft(draft.Id, default));
        Assert.IsType<NotFoundResult>(await As(_outsider).GetPublication(assigned.Id, null, null, default));
        Assert.IsType<NotFoundResult>(await As(_otherTeacher, true).GetReport(assigned.Id, default));
        Assert.Equal(free.Id, Assert.Single(Read<KnowledgeCheckIndex>(await As(_outsider).List(default)).Publications).Id);

        var attempt = Read<KnowledgeCheckAttemptView>(await As(_outsider).StartAttempt(free.Id, new(), null, null, default));
        Assert.IsType<NotFoundResult>(await As(_student).GetAttempt(free.Id, attempt.Id, null, null, default));
        Assert.IsType<NotFoundResult>(await teacher.GetReport(free.Id, default));
        Assert.IsType<NotFoundResult>(await As(_outsider).GetPublication(free.Id, Guid.NewGuid(), null, default));
        Assert.IsType<NotFoundResult>(await As(_outsider).GetPublication(free.Id, null, "block", default));
    }

    [Fact]
    public async Task OnlyTheManagerCanTrialThePublishedSnapshotWithoutAttemptsOrReleasingAnswers()
    {
        var teacher = As(_teacher, true);
        var original = Choice();
        var draft = Read<KnowledgeCheckDraftView>(await teacher.Create(Draft(original), default));
        var assigned = Read<KnowledgeCheckPublicationView>(await teacher.Publish(draft.Id, new(_hold, 1, "manual"), default));
        var free = Read<KnowledgeCheckPublicationView>(await teacher.Publish(draft.Id, new(null, null, "after-submit"), default));
        Read<KnowledgeCheckDraftView>(await teacher.Update(draft.Id, Draft(Choice() with { CorrectOptions = [1] }), default));

        Assert.IsType<UnauthorizedResult>(await As(null).GetTrial(assigned.Id, default));
        Assert.IsType<ForbidResult>(await As(_student).GetTrial(assigned.Id, default));
        Assert.IsType<ForbidResult>(await As(_student).GetTrial(free.Id, default));
        Assert.IsType<NotFoundResult>(await As(_otherTeacher, true).GetTrial(assigned.Id, default));
        Assert.IsType<NotFoundResult>(await As(_otherTeacher, true).GetTrial(free.Id, default));

        var trial = Read<KnowledgeCheckTrial>(await teacher.GetTrial(assigned.Id, default));
        Assert.True(trial.WaitForFeedback);
        Assert.False(trial.IsPractice);
        Assert.Equal(original.Id, Assert.Single(trial.Questions).Id);
        Assert.Equal(original.CorrectOptions, trial.Questions[0].CorrectOptions);
        var practice = Read<KnowledgeCheckTrial>(await teacher.GetTrial(free.Id, default));
        Assert.True(practice.IsPractice);
        Assert.False(practice.WaitForFeedback);
        Assert.Empty(await _db.KnowledgeCheckAttempts.ToArrayAsync());
        Assert.False((await _db.KnowledgeCheckPublications.AsNoTracking().SingleAsync(p => p.Id == assigned.Id)).FeedbackReleased);
        var attempt = Read<KnowledgeCheckAttemptView>(await As(_student).StartAttempt(assigned.Id, new(), null, null, default));
        Assert.Null(attempt.Results);
        Assert.DoesNotContain(original.Explanation, JsonSerializer.Serialize(attempt));
    }

    [Fact]
    public async Task AttemptsResumeGradeAndProtectFeedbackUntilReleased()
    {
        var single = Choice() with
        {
            OptionExplanations = ["  Den første forklaring.  ", "Den anden forklaring."],
            LearnMoreUrl = "https://example.com/guide",
            LearnMoreTitle = "  Kildens navn  ",
            LearnMoreDescription = "Læs om svarmulighederne."
        };
        var multiple = Choice() with { Kind = "multiple", CorrectOptions = [0, 1] };
        var boolean = Choice() with { Kind = "boolean", CorrectOptions = [0] };
        var automatic = Question("short", accepted: ["  Øl & blåbær  "]);
        var manual = Question("short") with { ManualGrading = true };
        var teacher = As(_teacher, true);
        var draft = Read<KnowledgeCheckDraftView>(await teacher.Create(Draft(single, multiple, boolean, automatic, manual), default));
        Assert.IsType<BadRequestObjectResult>(await teacher.Publish(draft.Id, new(null, null, "after-submit"), default));
        var publication = Read<KnowledgeCheckPublicationView>(await teacher.Publish(draft.Id, new(_hold, 1, "manual"), default));
        var student = As(_student);
        var first = Read<KnowledgeCheckAttemptView>(await student.StartAttempt(publication.Id, new(), null, null, default));
        Assert.Null(first.Results);
        Assert.DoesNotContain("DEN KORREKTE FORKLARING", JsonSerializer.Serialize(first));
        Assert.DoesNotContain("Den første forklaring.", JsonSerializer.Serialize(first));
        Assert.DoesNotContain("Kildens navn", JsonSerializer.Serialize(first));
        Assert.IsType<ConflictObjectResult>(
            await student.SubmitAttempt(publication.Id, first.Id, new(first.Revision), null, null, default));

        KnowledgeCheckAnswer[] answers =
        [
            new(single.Id, [0], null), new(multiple.Id, [1, 0], null), new(boolean.Id, [0], null),
            new(automatic.Id, [], "øl  &  BLÅBÆR"), new(manual.Id, [], "Min begrundelse")
        ];
        var save = new KnowledgeCheckSave(first.Revision, 4, answers);
        var saved = Read<KnowledgeCheckAttemptView>(await student.SaveAttempt(publication.Id, first.Id, save, null, null, default));
        var replay = Read<KnowledgeCheckAttemptView>(await student.SaveAttempt(publication.Id, first.Id, save, null, null, default));
        Assert.Equal(saved.Revision, replay.Revision);
        Assert.IsType<ConflictObjectResult>(await student.SaveAttempt(publication.Id, first.Id, save with { QuestionIndex = 1 }, null, null, default));
        var resumed = Read<KnowledgeCheckAttemptView>(await student.StartAttempt(publication.Id, new(), null, null, default));
        Assert.Equal(first.Id, resumed.Id);
        Assert.Equal(4, resumed.QuestionIndex);
        Assert.Equal(5, resumed.Answers.Length);
        Assert.Equal(new[] { "Sandt", "Falsk" }, resumed.Questions[2].Options);

        var submitted = Read<KnowledgeCheckAttemptView>(await student.SubmitAttempt(publication.Id, first.Id, new(resumed.Revision), null, null, default));
        Assert.Equal("submitted", submitted.Status);
        Assert.Null(submitted.Score);
        Assert.IsType<ConflictObjectResult>(await student.StartAttempt(publication.Id, new(), null, null, default));
        Assert.IsType<NotFoundResult>(await As(_peer).GetAttempt(publication.Id, first.Id, null, null, default));
        var report = Read<KnowledgeCheckReport>(await teacher.GetReport(publication.Id, default));
        Assert.Equal("Sofie", Assert.Single(report.Participants).DisplayName);
        var pending = Assert.Single(report.PendingGrades);
        Assert.Equal(manual.Id, pending.QuestionId);
        Assert.Equal("Min begrundelse", pending.Answer);
        Assert.Equal(new[] { 1, 1 }, report.Questions[1].OptionCounts);
        Assert.Equal(1, report.Questions[3].CorrectCount);
        Assert.Equal(0, report.Questions[4].GradedCount);
        Assert.IsType<NotFoundResult>(await As(_peer).GradeAttempt(publication.Id, first.Id, manual.Id, new(true, null), default));
        Assert.IsType<NoContentResult>(await teacher.GradeAttempt(publication.Id, first.Id, manual.Id, new(true, "God begrundelse"), default));
        var graded = Read<KnowledgeCheckAttemptView>(await student.GetAttempt(publication.Id, first.Id, null, null, default));
        Assert.Equal("graded", graded.Status);
        Assert.Null(graded.Score);
        Assert.Null(graded.Results);
        await teacher.ReleaseFeedback(publication.Id, default);
        var result = Read<KnowledgeCheckAttemptView>(await student.GetAttempt(publication.Id, first.Id, null, null, default));
        Assert.Equal(5, result.Score);
        Assert.Equal("God begrundelse", result.Results![4].Comment);
        Assert.Equal(new[] { "Den første forklaring.", "Den anden forklaring." }, result.Results[0].OptionExplanations);
        Assert.Equal("https://example.com/guide", result.Results[0].LearnMoreUrl);
        Assert.Equal("Kildens navn", result.Results[0].LearnMoreTitle);
        Assert.Equal("Læs om svarmulighederne.", result.Results[0].LearnMoreDescription);
        Assert.Null(Assert.Single(Read<KnowledgeCheckIndex>(await As(_peer).List(default)).Publications).LatestAttemptId);
    }

    [Fact]
    public async Task CheckedFreeAnswersArePrivatePersistentAndCannotBeChangedByAutosave()
    {
        var first = Choice() with
        {
            Kind = "multiple", Options = ["A", "B", "C"], CorrectOptions = [1, 2],
            Explanation = "Forklarer det kontrollerede svar",
            OptionExplanations = ["Kun A", "Kun B", "Kun C"],
            LearnMoreUrl = "https://example.com/forklaring",
            LearnMoreTitle = "Læs om spørgsmålet"
        };
        var second = Question("short", accepted: ["æble og pære", "UNIKT_ANDENT_FACIT"]) with { Explanation = "HEMMELIG_FORKLARING" };
        var teacher = As(_teacher, true);
        var draft = Read<KnowledgeCheckDraftView>(await teacher.Create(Draft(first, second), default));
        var publication = Read<KnowledgeCheckPublicationView>(await teacher.Publish(draft.Id, new(null, null, "after-submit"), default));
        var student = As(_student);
        var attempt = Read<KnowledgeCheckAttemptView>(await student.StartAttempt(publication.Id, new(), null, null, default));
        Assert.Null(attempt.CheckedResults);
        var selected = new KnowledgeCheckAnswer(first.Id, [2, 0], null);
        var request = new KnowledgeCheckCheck(attempt.Revision, selected);
        Assert.IsType<NotFoundResult>(await As(_peer).CheckAnswer(publication.Id, attempt.Id, request, null, null, default));
        Assert.IsType<NotFoundResult>(await student.CheckAnswer(publication.Id, attempt.Id, request,
            Guid.NewGuid(), "unbound-block", default));
        Assert.IsType<BadRequestObjectResult>(await student.CheckAnswer(publication.Id, attempt.Id,
            request with { Answer = selected with { SelectedOptions = [] } }, null, null, default));

        var checkedAttempt = Read<KnowledgeCheckAttemptView>(await student.CheckAnswer(publication.Id, attempt.Id, request, null, null, default));
        Assert.Equal("started", checkedAttempt.Status);
        Assert.Equal(attempt.Revision + 1, checkedAttempt.Revision);
        Assert.Null(checkedAttempt.Score);
        Assert.Null(checkedAttempt.Results);
        var result = Assert.Single(checkedAttempt.CheckedResults!);
        Assert.Equal(first.Id, result.QuestionId);
        Assert.False(result.Correct);
        Assert.Equal(first.CorrectOptions, result.CorrectOptions);
        Assert.Equal(first.OptionExplanations, result.OptionExplanations);
        Assert.Equal(first.LearnMoreTitle, result.LearnMoreTitle);
        var response = JsonSerializer.Serialize(checkedAttempt);
        Assert.DoesNotContain(second.Explanation, response, StringComparison.Ordinal);
        Assert.DoesNotContain("UNIKT_ANDENT_FACIT", response, StringComparison.Ordinal);

        var replay = Read<KnowledgeCheckAttemptView>(await student.CheckAnswer(publication.Id, attempt.Id,
            request with { Answer = selected with { SelectedOptions = [0, 2] } }, null, null, default));
        Assert.Equal(checkedAttempt.Revision, replay.Revision);
        Assert.IsType<ConflictObjectResult>(await student.CheckAnswer(publication.Id, attempt.Id,
            request with { Revision = replay.Revision, Answer = selected with { SelectedOptions = [1, 2] } }, null, null, default));
        var oldClientRetry = Read<KnowledgeCheckAttemptView>(await student.SaveAttempt(publication.Id, attempt.Id,
            new(attempt.Revision, 0, []), null, null, default));
        Assert.Equal(replay.Revision, oldClientRetry.Revision);
        Assert.Equal(new[] { 0, 2 }, Assert.Single(oldClientRetry.Answers).SelectedOptions);

        var otherAnswer = new KnowledgeCheckAnswer(second.Id, [], "  ÆBLE  OG  PÆRE  ");
        Assert.IsType<ConflictObjectResult>(await student.CheckAnswer(publication.Id, attempt.Id,
            new(attempt.Revision, otherAnswer), null, null, default));
        var changed = new KnowledgeCheckSave(replay.Revision, 1, [selected with { SelectedOptions = [1, 2] }, otherAnswer]);
        var saved = Read<KnowledgeCheckAttemptView>(await student.SaveAttempt(publication.Id, attempt.Id, changed, null, null, default));
        Assert.Equal(new[] { 0, 2 }, saved.Answers[0].SelectedOptions);
        Assert.False(Assert.Single(saved.CheckedResults!).Correct);
        Assert.Equal(1, saved.QuestionIndex);

        var resumed = Read<KnowledgeCheckAttemptView>(await student.GetAttempt(publication.Id, attempt.Id, null, null, default));
        Assert.Equal(first.Id, Assert.Single(resumed.CheckedResults!).QuestionId);
        var secondChecked = Read<KnowledgeCheckAttemptView>(await student.CheckAnswer(publication.Id, attempt.Id,
            new(resumed.Revision, otherAnswer), null, null, default));
        Assert.Equal(2, secondChecked.CheckedResults!.Length);
        Assert.True(secondChecked.CheckedResults[1].Correct);
        var submitted = Read<KnowledgeCheckAttemptView>(await student.SubmitAttempt(publication.Id, attempt.Id,
            new(secondChecked.Revision), null, null, default));
        Assert.Equal(1, submitted.Score);
        Assert.Null(submitted.CheckedResults);
        Assert.Equal(2, submitted.Results!.Length);
        Assert.False(submitted.Results[0].Correct);
    }

    [Theory]
    [InlineData("after-submit")]
    [InlineData("manual")]
    public async Task HoldAttemptsCannotCheckIndividualAnswers(string feedbackMode)
    {
        var question = Choice();
        var teacher = As(_teacher, true);
        var draft = Read<KnowledgeCheckDraftView>(await teacher.Create(Draft(question), default));
        var hold = Read<KnowledgeCheckPublicationView>(await teacher.Publish(draft.Id, new(_hold, 1, feedbackMode), default));
        var student = As(_student);
        var attempt = Read<KnowledgeCheckAttemptView>(await student.StartAttempt(hold.Id, new(), null, null, default));
        Assert.IsType<ForbidResult>(await student.CheckAnswer(hold.Id, attempt.Id,
            new(attempt.Revision, new(question.Id, [0], null)), null, null, default));
        var resumed = Read<KnowledgeCheckAttemptView>(await student.GetAttempt(hold.Id, attempt.Id, null, null, default));
        Assert.Equal(attempt.Revision, resumed.Revision);
        Assert.Empty(resumed.Answers);
        Assert.Null(resumed.CheckedResults);
        Assert.Null(resumed.Results);
    }

    [Fact]
    public async Task VersionAndAttemptsRemainStableAcrossRepublishRetrialAndClose()
    {
        var question = Choice() with
        {
            OptionExplanations = ["Den oprindelige forklaring.", ""],
            LearnMoreUrl = "https://example.com/oprindelig",
            LearnMoreTitle = "Oprindelig kilde"
        };
        var teacher = As(_teacher, true);
        var draft = Read<KnowledgeCheckDraftView>(await teacher.Create(Draft(question), default));
        var publish = new KnowledgeCheckPublish(_hold, 2, "after-submit", draft.Revision, Guid.NewGuid());
        var initial = Read<KnowledgeCheckPublicationView>(await teacher.Publish(draft.Id, publish, default));
        Assert.Equal(initial.Id, Read<KnowledgeCheckPublicationView>(await teacher.Publish(draft.Id, publish, default)).Id);
        var students = As(_student);
        var action = new KnowledgeCheckStart(Guid.NewGuid());
        var first = Read<KnowledgeCheckAttemptView>(await students.StartAttempt(initial.Id, action, null, null, default));
        var saved = Read<KnowledgeCheckAttemptView>(await students.SaveAttempt(initial.Id, first.Id,
            new(first.Revision, 0, [new(question.Id, [0], null)]), null, null, default));
        var submitted = Read<KnowledgeCheckAttemptView>(await students.SubmitAttempt(initial.Id, first.Id, new(saved.Revision), null, null, default));
        var duplicate = Read<KnowledgeCheckAttemptView>(await students.SubmitAttempt(initial.Id, first.Id, new(saved.Revision), null, null, default));
        Assert.Equal(submitted.SubmittedAtUtc, duplicate.SubmittedAtUtc);
        Assert.Equal(submitted.Id, Read<KnowledgeCheckAttemptView>(await students.StartAttempt(initial.Id, action, null, null, default)).Id);

        var second = Read<KnowledgeCheckAttemptView>(await students.StartAttempt(initial.Id, new(), null, null, default));
        var secondSaved = Read<KnowledgeCheckAttemptView>(await students.SaveAttempt(initial.Id, second.Id,
            new(second.Revision, 0, [new(question.Id, [1], null)]), null, null, default));
        var secondResult = Read<KnowledgeCheckAttemptView>(await students.SubmitAttempt(initial.Id, second.Id, new(secondSaved.Revision), null, null, default));
        Assert.Equal(0, secondResult.Score);
        var report = Read<KnowledgeCheckReport>(await teacher.GetReport(initial.Id, default));
        Assert.Equal(second.Id, Assert.Single(report.Participants).AttemptId);
        Assert.Equal(new[] { 0, 1 }, Assert.Single(report.Questions).OptionCounts);

        var change = Draft(question with
        {
            CorrectOptions = [1],
            OptionExplanations = ["", "Den nye forklaring."],
            LearnMoreUrl = "https://example.com/ny",
            LearnMoreTitle = "Ny kilde"
        }) with { Revision = draft.Revision, Title = "Nyt navn" };
        var updated = Read<KnowledgeCheckDraftView>(await teacher.Update(draft.Id, change, default));
        Assert.IsType<ConflictObjectResult>(await teacher.Update(draft.Id, change, default));
        var next = Read<KnowledgeCheckPublicationView>(await teacher.Publish(draft.Id, publish with
        {
            Revision = updated.Revision, RequestId = Guid.NewGuid()
        }, default));
        Assert.NotEqual(initial.Id, next.Id);
        await teacher.ClosePublication(initial.Id, default);
        Assert.IsType<ConflictObjectResult>(await students.StartAttempt(initial.Id, new(), null, null, default));
        var historical = Read<KnowledgeCheckAttemptView>(await students.GetAttempt(initial.Id, first.Id, null, null, default));
        Assert.Equal(1, historical.Score);
        var historicalFeedback = Assert.Single(historical.Results!);
        Assert.Equal("Den oprindelige forklaring.", historicalFeedback.OptionExplanations![0]);
        Assert.Equal("Oprindelig kilde", historicalFeedback.LearnMoreTitle);
        Assert.Equal("https://example.com/oprindelig", historicalFeedback.LearnMoreUrl);
        var list = Read<KnowledgeCheckIndex>(await students.List(default));
        Assert.Equal(next.Id, Assert.Single(list.Publications).Id);
        Assert.All(list.History, item => Assert.True(item.CanOpen));
        Assert.Equal(2, list.History.Length);
    }

    [Fact]
    public async Task PilotIsAnOwnedEditableDraft()
    {
        var teacher = As(_teacher, true);
        var pilot = Read<KnowledgeCheckDraftView>(await teacher.CreatePilot(default));
        Assert.Contains("Control Flow", pilot.Title);
        Assert.NotEmpty(pilot.Questions);
        Assert.IsType<NotFoundResult>(await As(_otherTeacher, true).GetDraft(pilot.Id, default));
        Assert.Empty(Read<KnowledgeCheckIndex>(await As(_student).List(default)).Publications);
        Assert.Equal(pilot.Id, Assert.Single(Read<KnowledgeCheckIndex>(await teacher.List(default)).Owned).Id);
    }

    [Fact]
    public async Task ConcurrentStartsAndSubmitsAcrossDatabaseContextsKeepOneAttempt()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lup-knowledge-check-race-{Guid.NewGuid():N}.db");
        var connection = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false, DefaultTimeout = 15 }.ToString();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        var question = Choice();
        try
        {
            await using var setup = new AppDbContext(options);
            await setup.Database.EnsureCreatedAsync();
            await setup.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
            var teacher = As(_teacher, true, setup);
            var draft = Read<KnowledgeCheckDraftView>(await teacher.Create(Draft(question), default));
            var publication = Read<KnowledgeCheckPublicationView>(await teacher.Publish(draft.Id, new(null, null, "after-submit"), default));
            await using var firstDb = new AppDbContext(options);
            await using var secondDb = new AppDbContext(options);
            var firstStudent = As(_student, context: firstDb);
            var secondStudent = As(_student, context: secondDb);

            var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task<IActionResult> Start(KnowledgeChecksController controller)
            {
                await startGate.Task;
                return await controller.StartAttempt(publication.Id, new(Guid.NewGuid()), null, null, default);
            }
            var firstStart = Task.Run(() => Start(firstStudent));
            var secondStart = Task.Run(() => Start(secondStudent));
            startGate.SetResult();
            var starts = await Task.WhenAll(firstStart, secondStart).WaitAsync(TimeSpan.FromSeconds(20));
            var attempt = Read<KnowledgeCheckAttemptView>(starts[0]);
            Assert.Equal(attempt.Id, Read<KnowledgeCheckAttemptView>(starts[1]).Id);
            firstDb.ChangeTracker.Clear();
            secondDb.ChangeTracker.Clear();

            var saved = Read<KnowledgeCheckAttemptView>(await firstStudent.SaveAttempt(publication.Id, attempt.Id,
                new(attempt.Revision, 0, [new(question.Id, [0], null)]), null, null, default));
            firstDb.ChangeTracker.Clear();
            var submitGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task<IActionResult> Submit(KnowledgeChecksController controller)
            {
                await submitGate.Task;
                return await controller.SubmitAttempt(publication.Id, attempt.Id, new(saved.Revision), null, null, default);
            }
            var firstSubmit = Task.Run(() => Submit(firstStudent));
            var secondSubmit = Task.Run(() => Submit(secondStudent));
            submitGate.SetResult();
            var results = await Task.WhenAll(firstSubmit, secondSubmit).WaitAsync(TimeSpan.FromSeconds(20));
            var version = Read<KnowledgeCheckAttemptView>(results[0]);
            var duplicate = Read<KnowledgeCheckAttemptView>(results[1]);
            Assert.Equal("graded", version.Status);
            Assert.Equal(1, version.Score);
            Assert.Equal(version.Revision, duplicate.Revision);
            Assert.Equal(version.SubmittedAtUtc, duplicate.SubmittedAtUtc);
            Assert.Equal(attempt.Id, Assert.Single(await setup.KnowledgeCheckAttempts.AsNoTracking().ToListAsync()).Id);
        }
        finally
        {
            foreach (var file in new[] { path, path + "-wal", path + "-shm" })
                if (File.Exists(file)) File.Delete(file);
        }
    }

    [Fact]
    public async Task ClassQuizBelongsToTheSelectedHoldAndLeavesItsDirectoryWhenFinished()
    {
        LiveKnowledgeChecksController Live(Guid sub, bool teacher = false) =>
            new(_db) { ControllerContext = As(sub, teacher).ControllerContext };
        var host = Live(_teacher, true);
        var pupil = Live(_student);
        var draft = Read<KnowledgeCheckDraftView>(await As(_teacher, true).Create(Draft(Choice()), default));
        var request = new LiveQuizCreate(draft.Id, true, 20, _hold);
        Assert.IsType<ForbidResult>(await pupil.Create(request, default));
        Assert.IsType<NotFoundResult>(await Live(_otherTeacher, true).Create(request, default));
        Assert.IsType<NotFoundResult>(await Live(_outsider).HoldRooms(_hold, default));
        var standalone = Read<LiveQuizState>(await host.Create(request with { HoldId = null }, default));
        var room = Read<LiveQuizState>(await host.Create(request, default));
        var item = Assert.Single(Read<HoldQuizRoom[]>(await pupil.HoldRooms(_hold, default)));
        Assert.Equal(room.Code, item.Code);
        Assert.NotEqual(standalone.Code, item.Code);
        Assert.False(item.IsHost);
        Assert.True(Assert.Single(Read<HoldQuizRoom[]>(await host.HoldRooms(_hold, default))).IsHost);

        var player = Read<LiveQuizJoined>(await pupil.Join(room.Code, new("Sofie"), default));
        var question = Read<LiveQuizState>(await host.Advance(room.Code, new(room.Phase, room.QuestionIndex), default));
        pupil.Request.Headers[LiveQuiz.PlayerHeader] = player.PlayerToken;
        var reveal = Read<LiveQuizState>(await pupil.Answer(room.Code, new(question.QuestionIndex, [0]), default));
        Assert.Equal(LiveQuiz.Reveal, reveal.Phase);
        Assert.Equal(LiveQuiz.Finished, Read<LiveQuizState>(await host.End(room.Code, default)).Phase);
        Assert.Empty(Read<HoldQuizRoom[]>(await pupil.HoldRooms(_hold, default)));
    }

    [Fact]
    public async Task ClassQuizHostExtendsOncePerDeadlineWithoutChangingSpeedPointsOrReopeningAnswers()
    {
        var host = LiveAs(_teacher, true);
        var guest = LiveAs(null);
        var draft = Read<KnowledgeCheckDraftView>(await As(_teacher, true).Create(Draft(Choice(), Choice()), default));
        var room = Read<LiveQuizState>(await host.Create(new(draft.Id, true, ShuffleQuestions: true), default));
        var code = room.Code;
        var player = Read<LiveQuizJoined>(await guest.Join(code, new("Bo"), default));
        guest.Request.Headers[LiveQuiz.PlayerHeader] = player.PlayerToken;
        var state = Read<LiveQuizState>(await host.Advance(code, new(LiveQuiz.Lobby, -1), default));
        Assert.True(state.SpeedBonus);
        var original = state.DeadlineUtc!.Value;
        var extend = new LiveQuizExtend(0, original);
        Assert.IsType<UnauthorizedResult>(await guest.Extend(code, extend, default));
        Assert.IsType<ForbidResult>(await LiveAs(_student).Extend(code, extend, default));
        Assert.IsType<NotFoundObjectResult>(await LiveAs(_otherTeacher, true).Extend(code, extend, default));
        for (var i = 1; i <= 4; i++)
        {
            state = Read<LiveQuizState>(await host.Extend(code, new(0, state.DeadlineUtc!.Value), default));
            Assert.Equal(15 * i, state.ExtraSeconds);
            Assert.Equal(original.AddSeconds(15 * i), state.DeadlineUtc);
            Assert.IsType<ConflictObjectResult>(await host.Extend(code, extend, default));
        }
        var capped = new LiveQuizExtend(0, state.DeadlineUtc!.Value);
        Assert.IsType<ConflictObjectResult>(await host.Extend(code, capped, default));
        var reveal = Read<LiveQuizState>(await guest.Answer(code, new(0, [0]), default));
        Assert.Equal(1, reveal.Reveal!.CorrectCount);
        Assert.InRange(reveal.Personal!.Points!.Value, 500, 1000);
        Assert.IsType<ConflictObjectResult>(await host.Extend(code, capped, default));
        var next = Read<LiveQuizState>(await host.Advance(code, new(LiveQuiz.Reveal, 0, true), default));
        Assert.Equal(0, next.ExtraSeconds);
        Assert.Null(next.Recap);
        Assert.Equal(next.ServerNowUtc.AddSeconds(20), next.DeadlineUtc);
        Assert.IsType<ConflictObjectResult>(await host.Extend(code, capped, default));
        var done = Read<LiveQuizState>(await host.End(code, default));
        Assert.Equal(reveal.Personal.Points, Assert.Single(done.Standings).Score);
        Assert.Equal(0, done.Recap![1].AnsweredCount);
    }

    [Fact]
    public async Task ClassQuizRecapCountsWholeAnswersAndKeepsPersonalRepliesPrivate()
    {
        var host = LiveAs(_teacher, true);
        var first = LiveAs(null);
        var second = LiveAs(null);
        var late = LiveAs(null);
        var multi = Question("multiple") with { Options = ["En", "To", "Tre"], CorrectOptions = [0, 1] };
        var draft = Read<KnowledgeCheckDraftView>(await As(_teacher, true).Create(
            Draft(multi, Question("short", ["det rigtige"]), Choice() with { Prompt = "Ikke spillet" }), default));
        var room = Read<LiveQuizState>(await host.Create(new(draft.Id, true, SpeedBonus: false), default));
        var code = room.Code;
        async Task Join(LiveKnowledgeChecksController guest, string name)
        {
            var joined = Read<LiveQuizJoined>(await guest.Join(code, new(name), default));
            guest.Request.Headers[LiveQuiz.PlayerHeader] = joined.PlayerToken;
        }
        await Join(first, "A");
        await Join(second, "B");
        await host.Advance(code, new(LiveQuiz.Lobby, -1), default);
        var locked = Read<LiveQuizState>(await first.Answer(code, new(0, [1, 0]), default));
        Assert.Null(locked.Reveal);
        Assert.Null(locked.Recap);
        Assert.False(locked.SpeedBonus);
        var reveal = Read<LiveQuizState>(await second.Answer(code, new(0, [0]), default));
        Assert.Equal(1, reveal.Reveal!.CorrectCount);
        Assert.Equal([2, 1, 0], reveal.Reveal.AnswerCounts);
        await Join(late, "C");
        var afterReveal = Read<LiveQuizState>(await late.State(code, default));
        Assert.Equal(2, afterReveal.PlayerCount);
        Assert.True(afterReveal.Personal!.JoinedAfterQuestion);
        Assert.Null(afterReveal.Personal.Correct);
        var next = Read<LiveQuizState>(await host.Advance(code, new(LiveQuiz.Reveal, 0, true), default));
        Assert.Equal(1, next.QuestionIndex);
        Assert.Equal(3, next.PlayerCount);
        Assert.Null(next.Recap);
        Assert.IsType<ConflictObjectResult>(await host.Advance(code, new(LiveQuiz.Reveal, 0, true), default));
        await first.Answer(code, new(1, [], "min private tekst"), default);
        await second.Answer(code, new(1, [], "det rigtige"), default);
        await host.Advance(code, new(LiveQuiz.Question, 1), default);
        await host.Advance(code, new(LiveQuiz.Reveal, 1), default);
        var done = Read<LiveQuizState>(await host.End(code, default));
        Assert.Equal([1000, 1000, 0], done.Standings.Select(s => s.Score));
        Assert.Equal([1, 1, 3], done.Standings.Select(s => s.Rank));
        Assert.Equal([2, 3], done.Recap!.Select(r => r.PlayerCount));
        Assert.All(done.Recap!, r =>
        {
            Assert.Null(r.Response);
            Assert.Equal(1, r.CorrectCount);
            Assert.Equal(2, r.AnsweredCount);
        });
        Assert.DoesNotContain("min private tekst", JsonSerializer.Serialize(done));
        Assert.DoesNotContain("Ikke spillet", JsonSerializer.Serialize(done));
        var own = Read<LiveQuizState>(await first.State(code, default));
        Assert.Equal(1000, own.Recap![0].Response!.Points);
        Assert.Equal("min private tekst", own.Recap[1].Response!.Text);
        Assert.DoesNotContain("min private tekst", JsonSerializer.Serialize(Read<LiveQuizState>(await second.State(code, default))));
        Assert.Null(Assert.Single(Read<LiveQuizState>(await late.State(code, default)).Recap!).Response);
        Assert.IsType<NotFoundObjectResult>(await LiveAs(null).State(code, default));
    }

    private LiveKnowledgeChecksController LiveAs(Guid? sub, bool teacher = false) =>
        new(_db) { ControllerContext = As(sub, teacher).ControllerContext };

    [Fact]
    public async Task RehearsalMixesOnlyOwnGradedPracticeMistakesWithoutRecordingAnotherAttempt()
    {
        var teacher = As(_teacher, true);
        var student = As(_student);
        var questions = Enumerable.Range(0, 13).Select(_ => Choice()).ToArray();
        var draft = Read<KnowledgeCheckDraftView>(await teacher.Create(Draft(questions), default));
        var first = Read<KnowledgeCheckPublicationView>(await teacher.Publish(draft.Id, new(null, null, "after-submit"), default));
        var assigned = Read<KnowledgeCheckPublicationView>(await teacher.Publish(draft.Id, new(_hold, 1, "manual"), default));
        var otherDraft = Read<KnowledgeCheckDraftView>(await teacher.Create(Draft(Choice()), default));
        var second = Read<KnowledgeCheckPublicationView>(await teacher.Publish(otherDraft.Id, new(null, null, "after-submit"), default));

        async Task<Guid> Complete(Guid publicationId)
        {
            var attempt = Read<KnowledgeCheckAttemptView>(await student.StartAttempt(publicationId, new(), null, null, default));
            var answers = attempt.Questions.Select(q => new KnowledgeCheckAnswer(q.Id, [q.Id == questions[0].Id ? 0 : 1], null)).ToArray();
            var saved = Read<KnowledgeCheckAttemptView>(await student.SaveAttempt(publicationId, attempt.Id,
                new(attempt.Revision, 0, answers), null, null, default));
            Read<KnowledgeCheckAttemptView>(await student.SubmitAttempt(publicationId, attempt.Id, new(saved.Revision), null, null, default));
            return attempt.Id;
        }

        var a = await Complete(first.Id);
        var b = await Complete(second.Id);
        var hold = await Complete(assigned.Id);
        var open = Read<KnowledgeCheckAttemptView>(await student.StartAttempt(first.Id, new(), null, null, default));
        await student.CheckAnswer(first.Id, open.Id, new(open.Revision, new(questions[2].Id, [1], null)), null, null, default);
        Assert.IsType<UnauthorizedResult>(await As(null).Rehearse([a], default));
        Assert.IsType<BadRequestResult>(await student.Rehearse(new Guid[11], default));
        Assert.Empty(Read<KnowledgeCheckRehearsalItem[]>(await As(_peer).Rehearse([a], default)));
        Assert.Empty(Read<KnowledgeCheckRehearsalItem[]>(await student.Rehearse([hold, open.Id], default)));
        var round = Read<KnowledgeCheckRehearsalItem[]>(await student.Rehearse([a, b, b], default));
        Assert.Equal(10, round.Select(row => row.Question.Id).Distinct().Count());
        Assert.Contains(round, row => row.Question.Id == otherDraft.Questions[0].Id);
        Assert.DoesNotContain(round, row => row.Question.Id == questions[0].Id);
        Assert.All(round, row => Assert.False(row.Result.Correct));
        Assert.Equal(4, await _db.KnowledgeCheckAttempts.CountAsync());
    }

    private KnowledgeChecksController As(Guid? sub, bool teacher = false, AppDbContext? context = null)
    {
        var claims = new List<Claim>();
        if (sub is Guid id) claims.Add(new("sub", id.ToString()));
        if (teacher) claims.Add(new("role", "Underviser"));
        var db = context ?? _db;
        return new(db, new CourseAccess(db))
        {
            ControllerContext = new()
            {
                HttpContext = new DefaultHttpContext { User = new(new ClaimsIdentity(claims, sub is null ? null : "test")) }
            }
        };
    }

    private static KnowledgeCheckDraft Draft(params KnowledgeCheckQuestion[] questions) =>
        new("GF2 Control Flow", "Vælg svaret", "GF2", 8, questions);

    private static KnowledgeCheckQuestion Choice() => Question("single") with { Options = ["Sandt", "Falsk"], CorrectOptions = [0] };

    private static KnowledgeCheckQuestion Question(string kind, string[]? accepted = null) =>
        new(Guid.NewGuid(), kind, "Dit svar?", [], [], accepted ?? [], false, "DEN KORREKTE FORKLARING", "/notion");

    private static T Read<T>(IActionResult result) =>
        Assert.IsType<T>(Assert.IsType<OkObjectResult>(result).Value);
}
