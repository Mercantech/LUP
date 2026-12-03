using System.Security.Claims;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed class PracticalQuestionsTests
{
    [Fact]
    public async Task Questions_are_private_until_a_teacher_answers_and_retries_are_safe()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var studentId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var student = For(db, studentId);
        var other = For(db, Guid.NewGuid());
        var teacher = For(db, teacherId, "Underviser");
        var guest = For(db, null);
        var ask = new AskPracticalQuestion(Guid.NewGuid(), studentId, " Hvor finder jeg mit skema? ");

        Assert.IsType<UnauthorizedResult>(await guest.Ask(ask, default));
        Assert.IsType<ConflictResult>(await other.Ask(ask, default));
        Assert.IsType<BadRequestResult>(await student.Ask(ask with { Question = " " }, default));
        Assert.IsType<NoContentResult>(await student.Ask(ask, default));
        Assert.IsType<NoContentResult>(await student.Ask(ask, default));
        Assert.IsType<ConflictResult>(await student.Ask(ask with { Question = "Et nyt spørgsmål" }, default));
        Assert.Empty((await guest.Get(default)).Questions);
        Assert.Empty((await other.Get(default)).Questions);
        Assert.False((await student.Get(default)).CanAnswer);
        Assert.Null(Assert.Single((await student.Get(default)).Questions).Answer);
        var inbox = await teacher.Get(default);
        Assert.True(inbox.CanAnswer);
        Assert.Equal("Hvor finder jeg mit skema?", Assert.Single(inbox.Questions).Question);

        var answer = new AnswerPracticalQuestion(teacherId, "I Lectio.");
        Assert.IsType<ForbidResult>(await student.Answer(ask.Id, answer, default));
        Assert.IsType<NoContentResult>(await teacher.Answer(ask.Id, answer, default));
        Assert.IsType<NoContentResult>(await teacher.Answer(ask.Id, answer, default));
        Assert.IsType<ConflictResult>(await teacher.Answer(ask.Id, answer with { Answer = "Et andet svar" }, default));
        var publicQuestion = Assert.Single((await guest.Get(default)).Questions);
        Assert.Equal("I Lectio.", publicQuestion.Answer);
        Assert.Equal("Testnavn", publicQuestion.AnsweredBy);
    }

    private static PracticalQuestionsController For(AppDbContext db, Guid? subject, string role = "Elev")
    {
        var http = new DefaultHttpContext();
        if (subject.HasValue)
            http.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new("sub", subject.ToString()!), new("role", role), new("name", "Testnavn")], "test"));
        return new PracticalQuestionsController(db) { ControllerContext = new() { HttpContext = http } };
    }
}