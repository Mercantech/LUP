using System.Security.Claims;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.KnowledgeChecks;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Characters;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed class CharacterKnowledgeCheckSeriesTests
{
    [Fact]
    public void SeriesCoversEveryCharacterProfileAndUsesSixQuestionsPerQuiz()
    {
        var entries = CharacterKnowledgeCheckCatalog.All.Values;
        Assert.Equal(CharacterCatalog.All.Select(character => character.Slug).Order(StringComparer.Ordinal),
            entries.Select(template => template.CharacterSlug).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Assert.Single(entries, template => template.CharacterSlug == "gitmejsen");
        Assert.All(entries, template =>
        {
            Assert.NotNull(CharacterCatalog.Find(template.CharacterSlug));
            Assert.Equal(6, template.Draft.Questions.Length);
            Assert.All(template.Draft.Questions, question =>
            {
                Assert.False(question.ManualGrading);
                Assert.False(string.IsNullOrWhiteSpace(question.Explanation));
            });
            Assert.Contains(template.Draft.Questions, question => question.LearnMoreUrl is not null);
        });
    }

    [Fact]
    public async Task ImportCreatesOneSeriesAndKeepsClosedPublicationsAndTeacherEdits()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var owner = Guid.NewGuid();
        var otherTeacher = Guid.NewGuid();

        var unverified = await KnowledgeCheckSeriesPublisher.RunCharacterSeriesAsync(db, owner, dryRun: true);
        Assert.Equal("owner_not_verified_as_teacher", Assert.Single(unverified.Issues).Code);
        db.NotebookProfiles.AddRange(
            new NotebookProfile { Sub = owner, IsTeacher = true, DisplayName = "Underviser", UpdatedAtUtc = DateTimeOffset.UtcNow },
            new NotebookProfile { Sub = otherTeacher, IsTeacher = true, DisplayName = "Anden underviser", UpdatedAtUtc = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();

        var dryRun = await KnowledgeCheckSeriesPublisher.RunCharacterSeriesAsync(db, owner, dryRun: true);
        var seriesCount = CharacterKnowledgeCheckCatalog.All.Count;
        Assert.Empty(dryRun.Issues);
        Assert.Equal(seriesCount, dryRun.DraftsToAdd);
        Assert.Equal(seriesCount, dryRun.PublicationsToAdd);
        Assert.Empty(await db.KnowledgeCheckQuizzes.ToListAsync());

        var first = await KnowledgeCheckSeriesPublisher.RunCharacterSeriesAsync(db, owner, dryRun: false);
        Assert.Empty(first.Issues);
        Assert.Equal(seriesCount, first.FinalActive);
        Assert.Equal(seriesCount, first.Published);
        var quizId = QuizId("raymond-manglende-raekke");
        var publication = await db.KnowledgeCheckPublications.AsNoTracking().SingleAsync(row => row.Version.QuizId == quizId);
        var teacher = Controller(db, owner, "Underviser");
        var original = Value<KnowledgeCheckDraftView>(await teacher.GetDraft(quizId, default));
        var changed = Value<KnowledgeCheckDraftView>(await teacher.Update(quizId,
            new("Raymonds lokale titel", original.Description, original.Topic, original.EstimatedMinutes, original.Questions, original.Revision), default));
        await db.KnowledgeCheckPublications.Where(row => row.Id == publication.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.IsActive, false));
        db.ChangeTracker.Clear();

        var repeated = await KnowledgeCheckSeriesPublisher.RunCharacterSeriesAsync(db, owner, dryRun: false);
        Assert.Empty(repeated.Issues);
        Assert.Equal(0, repeated.Published);
        Assert.Equal(1, repeated.PreviouslyClosed);
        Assert.Equal(seriesCount - 1, repeated.FinalActive);
        Assert.Equal(seriesCount, await db.KnowledgeCheckPublications.CountAsync());
        Assert.Equal(changed.Title, Value<KnowledgeCheckDraftView>(await teacher.GetDraft(quizId, default)).Title);

        var other = await KnowledgeCheckSeriesPublisher.RunCharacterSeriesAsync(db, otherTeacher, dryRun: false);
        Assert.All(other.Issues, issue => Assert.Equal("draft_owned_by_another_teacher", issue.Code));
        Assert.Equal(seriesCount, other.Issues.Length);
        Assert.Equal(seriesCount, await db.KnowledgeCheckQuizzes.CountAsync());
    }

    [Theory]
    [InlineData("uptimedaddy", "Fra alarm til stabil drift")]
    [InlineData("knud", "Temperaturerne i Knuds iglo")]
    public async Task SingleCharacterPublicationLeavesOtherMissingAndClosedQuizzesAlone(string slug, string expectedTitle)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var owner = Guid.NewGuid();
        db.NotebookProfiles.Add(new NotebookProfile
        {
            Sub = owner, IsTeacher = true, DisplayName = "Underviser", UpdatedAtUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        var noOwner = await KnowledgeCheckSeriesPublisher.RunCharacterAsync(db, slug, dryRun: false);
        Assert.Equal("no_unique_series_owner", Assert.Single(noOwner.Issues).Code);
        Assert.Empty((await KnowledgeCheckSeriesPublisher.RunCharacterSeriesAsync(db, owner, dryRun: false)).Issues);
        db.ChangeTracker.Clear();

        var target = Assert.Single(CharacterKnowledgeCheckCatalog.QuizIds(slug));
        Assert.All(CharacterKnowledgeCheckCatalog.All[target].Draft.Questions,
            question => Assert.Equal($"/characters/{slug}#character-gallery-title", question.LearnMoreUrl));
        var other = Assert.Single(CharacterKnowledgeCheckCatalog.QuizIds("karla"));
        await db.KnowledgeCheckQuizzes.Where(q => q.Id == target || q.Id == other).ExecuteDeleteAsync();
        var untouched = await db.KnowledgeCheckPublications.AsNoTracking().OrderBy(row => row.Id)
            .Select(row => new { row.Id, row.IsActive, row.VersionId }).ToArrayAsync();
        var preview = await KnowledgeCheckSeriesPublisher.RunCharacterAsync(db, slug, dryRun: true);
        Assert.Equal(1, preview.DraftsToAdd);
        Assert.Equal(1, preview.PublicationsToAdd);
        Assert.Empty(await Controller(db).CharacterExercises(slug, default));
        var result = await KnowledgeCheckSeriesPublisher.RunCharacterAsync(db, slug, dryRun: false);
        Assert.Equal(1, result.Published);
        Assert.Equal(owner, (await db.KnowledgeCheckQuizzes.SingleAsync(q => q.Id == target)).OwnerSub);
        Assert.False(await db.KnowledgeCheckQuizzes.AnyAsync(q => q.Id == other));
        var card = Assert.Single(await Controller(db).CharacterExercises(slug, default));
        Assert.Equal(expectedTitle, card.Title);
        Assert.Equal(6, card.QuestionCount);
        Assert.Equal(untouched, await db.KnowledgeCheckPublications.AsNoTracking()
            .Where(row => row.Id != card.Id).OrderBy(row => row.Id)
            .Select(row => new { row.Id, row.IsActive, row.VersionId }).ToArrayAsync());
        Assert.Equal(0, (await KnowledgeCheckSeriesPublisher.RunCharacterAsync(db, slug, dryRun: false)).Published);
        await db.KnowledgeCheckPublications.Where(p => p.Id == card.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(p => p.IsActive, false));
        Assert.Equal(1, (await KnowledgeCheckSeriesPublisher.RunCharacterAsync(db, slug, dryRun: false)).PreviouslyClosed);
        Assert.Empty(await Controller(db).CharacterExercises(slug, default));

        var another = QuizId("raymond-manglende-raekke");
        var otherOwner = Guid.NewGuid();
        await db.KnowledgeCheckQuizzes.Where(q => q.Id == another).ExecuteUpdateAsync(s => s.SetProperty(q => q.OwnerSub, otherOwner));
        var ambiguous = await KnowledgeCheckSeriesPublisher.RunCharacterAsync(db, "karla", dryRun: false);
        Assert.Equal("no_unique_series_owner", Assert.Single(ambiguous.Issues).Code);
        Assert.False(await db.KnowledgeCheckQuizzes.AnyAsync(q => q.Id == other));
    }

    [Fact]
    public async Task CharacterCardsAndCatalogUseNewestActivePracticeAndKeepOlderAttempts()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var owner = Guid.NewGuid();
        db.NotebookProfiles.Add(new NotebookProfile
        {
            Sub = owner, IsTeacher = true, DisplayName = "Underviser", UpdatedAtUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        Assert.Empty((await KnowledgeCheckSeriesPublisher.RunCharacterSeriesAsync(db, owner, dryRun: false)).Issues);

        var guest = Controller(db);
        var quizId = QuizId("raymond-manglende-raekke");
        var joinQuizId = QuizId("raymond-forbind-tabeller");
        var profiles = await guest.CharacterExercises("raymond", default);
        Assert.Equal(2, profiles.Length);
        var profile = Assert.Single(profiles, row => row.Title == CharacterKnowledgeCheckCatalog.All[quizId].Draft.Title);
        var joinProfile = Assert.Single(profiles, row => row.Title == CharacterKnowledgeCheckCatalog.All[joinQuizId].Draft.Title);
        var gitmejsen = Assert.Single(await guest.CharacterExercises("gitmejsen", default));
        Assert.Equal("Fra første commit til et merge", gitmejsen.Title);
        Assert.Equal(6, gitmejsen.QuestionCount);
        Assert.Empty(await guest.CharacterExercises("unknown", default));
        Assert.NotNull(typeof(KnowledgeChecksController).GetMethod(nameof(KnowledgeChecksController.CharacterExercises))!
            .GetCustomAttributes(typeof(AllowAnonymousAttribute), inherit: false).SingleOrDefault());
        var json = JsonSerializer.SerializeToElement(profile, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(new[] { "difficulty", "estimatedMinutes", "id", "questionCount", "title", "topic" },
            json.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.IsType<UnauthorizedResult>(await guest.GetPublication(profile.Id, null, null, default));

        var student = Controller(db, Guid.NewGuid(), "Elev");
        var attempt = Value<KnowledgeCheckAttemptView>(await student.StartAttempt(profile.Id, new(), null, null, default));
        var teacher = Controller(db, owner, "Underviser");
        var draft = Value<KnowledgeCheckDraftView>(await teacher.GetDraft(quizId, default));
        await teacher.Update(quizId, new("Raymond undersøger caféen", draft.Description, draft.Topic,
            draft.EstimatedMinutes, draft.Questions, draft.Revision), default);
        var next = Value<KnowledgeCheckPublicationView>(await teacher.Publish(quizId, new(null, null, "after-submit"), default));
        Assert.NotEqual(profile.Id, next.Id);
        Assert.Equal("raymond", next.CharacterHost?.Slug);
        Assert.True(next.IsCurrentPractice);
        Assert.Equal(new[] { next.Id, joinProfile.Id }.Order(),
            (await guest.CharacterExercises("raymond", default)).Select(row => row.Id).Order());

        var index = Value<KnowledgeCheckIndex>(await student.List(default));
        var hosted = index.Publications.Where(row => row.CharacterHost?.Slug == "raymond").ToArray();
        Assert.Equal(3, hosted.Length);
        Assert.Equal(new[] { next.Id, joinProfile.Id }.Order(),
            hosted.Where(row => row.IsCurrentPractice).Select(row => row.Id).Order());
        Assert.Contains(index.History, entry => entry.AttemptId == attempt.Id && entry.CanOpen);
        var previous = Value<KnowledgeCheckPublicationView>(await student.GetPublication(profile.Id, null, null, default));
        Assert.False(previous.IsCurrentPractice);
        Assert.Equal("raymond", previous.CharacterHost?.Slug);
        Assert.Equal(attempt.Id, Value<KnowledgeCheckAttemptView>(await student.GetAttempt(profile.Id, attempt.Id, null, null, default)).Id);

        var hold = new Hold
        {
            Id = Guid.NewGuid(), Name = "Prøvehold",
            Forloeb = new Forloeb { Id = Guid.NewGuid(), Name = "Undervisning", CreatedBySub = owner }
        };
        db.Hold.Add(hold);
        await db.SaveChangesAsync();
        var assigned = Value<KnowledgeCheckPublicationView>(await teacher.Publish(quizId, new(hold.Id, 1, "manual"), default));
        Assert.Null(assigned.CharacterHost);
        Assert.IsType<NotFoundResult>(await student.GetPublication(assigned.Id, null, null, default));
        Assert.Equal(new[] { next.Id, joinProfile.Id }.Order(),
            (await guest.CharacterExercises("raymond", default)).Select(row => row.Id).Order());

        await teacher.ClosePublication(next.Id, default);
        Assert.Equal(new[] { profile.Id, joinProfile.Id }.Order(),
            (await guest.CharacterExercises("raymond", default)).Select(row => row.Id).Order());
        await teacher.ClosePublication(profile.Id, default);
        Assert.Equal(joinProfile.Id, Assert.Single(await guest.CharacterExercises("raymond", default)).Id);
    }

    private static Guid QuizId(string key) =>
        CharacterKnowledgeCheckCatalog.All.Single(item => item.Value.Key == key).Key;

    private static KnowledgeChecksController Controller(AppDbContext db, Guid? sub = null, string role = "Elev") =>
        new(db, new CourseAccess(db))
        {
            ControllerContext = new()
            {
                HttpContext = new DefaultHttpContext
                {
                    User = sub is Guid identity
                        ? new(new ClaimsIdentity([new("sub", identity.ToString()), new("role", role)], "test"))
                        : new(new ClaimsIdentity())
                }
            }
        };

    private static T Value<T>(IActionResult result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result).Value);
}
