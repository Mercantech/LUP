using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/practical-questions")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PracticalQuestionsController(AppDbContext db) : ControllerBase
{
    public const string WriteRateLimit = "practical-questions-write";

    private Guid? Subject => User.Identity?.IsAuthenticated == true && UserClaims.GetSub(User) is Guid sub && sub != Guid.Empty
        ? sub
        : null;

    [HttpGet]
    [AllowAnonymous]
    public async Task<PracticalQuestionsDto> Get(CancellationToken ct)
    {
        var subject = Subject;
        var canAnswer = subject.HasValue && UserClaims.IsTeacher(User);
        var questions = await db.PracticalQuestions.AsNoTracking()
            .Where(x => x.Answer != null || canAnswer || x.AuthorSub == subject)
            .OrderBy(x => x.Answer != null)
            .ThenByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Select(x => new PracticalQuestionDto(x.Id, x.Question, x.Answer, x.AnsweredBy))
            .ToArrayAsync(ct);
        return new PracticalQuestionsDto(canAnswer, questions);
    }

    [HttpPost]
    [EnableRateLimiting(WriteRateLimit)]
    [RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> Ask(AskPracticalQuestion request, CancellationToken ct)
    {
        if (Subject is not Guid subject) return Unauthorized();
        if (subject != request.Subject) return Conflict();
        var question = request.Question?.Trim();
        if (request.Id == Guid.Empty || string.IsNullOrEmpty(question) || question.Length > PracticalQuestionLimits.QuestionLength || question.Contains('\0'))
            return BadRequest();

        var createdAt = DateTime.UtcNow;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO practical_questions ("Id", "AuthorSub", "CreatedAt", "Question")
            VALUES ({request.Id}, {subject}, {createdAt}, {question})
            ON CONFLICT ("Id") DO NOTHING
            """, ct);

        return await db.PracticalQuestions.AnyAsync(x => x.Id == request.Id && x.AuthorSub == subject && x.Question == question, ct)
            ? NoContent() : Conflict();
    }

    [HttpPut("{id:guid}/answer")]
    [EnableRateLimiting(WriteRateLimit)]
    [RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> Answer(Guid id, AnswerPracticalQuestion request, CancellationToken ct)
    {
        if (Subject is not Guid subject) return Unauthorized();
        if (!UserClaims.IsTeacher(User)) return Forbid();
        if (subject != request.Subject) return Conflict();
        var answer = request.Answer?.Trim();
        if (string.IsNullOrEmpty(answer) || answer.Length > PracticalQuestionLimits.AnswerLength || answer.Contains('\0'))
            return BadRequest();

        var answeredBy = UserClaims.EditorName(User) ?? "Underviser";
        var changed = await db.PracticalQuestions
            .Where(x => x.Id == id && x.Answer == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Answer, answer)
                .SetProperty(x => x.AnsweredBy, answeredBy), ct);
        if (changed > 0) return NoContent();

        var existing = await db.PracticalQuestions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (existing is null) return NotFound();
        return existing.Answer == answer ? NoContent() : Conflict();
    }
}