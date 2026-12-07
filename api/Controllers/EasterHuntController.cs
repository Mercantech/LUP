using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Easter;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/easter-hunt")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class EasterHuntController(IEasterHuntService hunt) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Summary(CancellationToken ct)
    {
        if (!TrySubject(out var subject)) return Unauthorized();
        if (!ExpectedSubject(subject, false)) return Conflict(new { error = "account_changed" });
        return Ok(await hunt.SummaryAsync(subject, ct));
    }

    [HttpPost("encounter"), RequestSizeLimit(1024)]
    public async Task<IActionResult> Encounter(CancellationToken ct)
    {
        if (!TrySubject(out var subject)) return Unauthorized();
        if (!ExpectedSubject(subject, true)) return Conflict(new { error = "account_changed" });
        return Ok(await hunt.EncounterAsync(subject, ct));
    }

    [HttpPost("encounters/{id:guid}/claim"), RequestSizeLimit(1024)]
    public async Task<IActionResult> Claim(Guid id, CancellationToken ct)
    {
        if (!TrySubject(out var subject)) return Unauthorized();
        if (!ExpectedSubject(subject, true)) return Conflict(new { error = "account_changed" });
        var result = await hunt.ClaimAsync(subject, id, ct);
        return result is null ? StatusCode(StatusCodes.Status410Gone, new { error = "egg_expired" }) : Ok(result);
    }

    private bool TrySubject(out Guid subject)
    {
        subject = UserClaims.GetSub(User) ?? Guid.Empty;
        return User.Identity?.IsAuthenticated == true && subject != Guid.Empty;
    }
    private bool ExpectedSubject(Guid subject, bool required) => Request.Headers.TryGetValue(ProfileNameRules.SubjectHeader, out var header)
        ? Guid.TryParse(header.ToString(), out var expected) && expected == subject : !required;
}
