using System.Net.Http.Headers;
using System.Text.Json;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Integrations.Samspil;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Mercantec.Tech.Api.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
[Route("api/me/samspil")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SamspilController(SamspilClient samspil) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<SamspilProfile>> Get(CancellationToken ct)
    {
        if (CheckAccount(false, out var subject, out var bearer) is { } failure) return failure;

        try
        {
            return Ok(new SamspilProfile(subject, await samspil.GetAsync(bearer, ct)));
        }
        catch (Exception ex) when (UpstreamFailure(ex, ct))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }

    [HttpGet("test")]
    public Task<ActionResult<SamspilAttempt>> GetTest(CancellationToken ct) => Attempt(null, ct);

    [HttpPut("test"), RequestSizeLimit(4096)]
    public Task<ActionResult<SamspilAttempt>> SaveTest(SamspilSubmission submission, CancellationToken ct)
    {
        if (submission is null || submission.Id == Guid.Empty || submission.Instrument != SamspilTest.Instrument ||
            !SamspilTest.ValidAnswers(submission.Answers))
            return Task.FromResult<ActionResult<SamspilAttempt>>(BadRequest());
        return Attempt(submission, ct);
    }

    private async Task<ActionResult<SamspilAttempt>> Attempt(SamspilSubmission? submission, CancellationToken ct)
    {
        if (CheckAccount(true, out var subject, out var bearer) is { } failure) return failure;
        try
        {
            return Ok(submission is null
                ? await samspil.ReadAttemptAsync(subject, bearer, ct)
                : await samspil.SaveAttemptAsync(subject, AccountName(), submission, bearer, ct));
        }
        catch (Exception ex) when (UpstreamFailure(ex, ct))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }

    private string AccountName()
    {
        var name = UserClaims.EditorName(User) ?? UserClaims.CleanEditorName(User.FindFirst("email")?.Value) ?? "Min profil";
        return name.Length <= 80 ? name : name[..(char.IsHighSurrogate(name[79]) ? 79 : 80)];
    }

    private ActionResult? CheckAccount(bool requireSubject, out Guid subject, out AuthenticationHeaderValue bearer)
    {
        subject = UserClaims.GetSub(User) ?? Guid.Empty;
        bearer = null!;
        if (User.Identity?.IsAuthenticated != true || subject == Guid.Empty ||
            !AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var header) ||
            !header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(header.Parameter))
            return Unauthorized();
        bearer = header;
        if (!Request.Headers.TryGetValue(ProfileNameRules.SubjectHeader, out var expected))
            return requireSubject ? Conflict() : null;
        return Guid.TryParse(expected, out var id) && id == subject ? null : Conflict();
    }

    private static bool UpstreamFailure(Exception ex, CancellationToken ct) =>
        ex is HttpRequestException or JsonException || ex is OperationCanceledException && !ct.IsCancellationRequested;
}
