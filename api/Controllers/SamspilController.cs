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
        if (User.Identity?.IsAuthenticated != true || UserClaims.GetSub(User) is not Guid subject || subject == Guid.Empty ||
            !AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var bearer) ||
            !bearer.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(bearer.Parameter))
            return Unauthorized();
        if (Request.Headers.TryGetValue(ProfileNameRules.SubjectHeader, out var expected) &&
            (!Guid.TryParse(expected, out var id) || id != subject))
            return Conflict();

        try
        {
            return Ok(new SamspilProfile(subject, await samspil.GetAsync(bearer, ct)));
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException ||
            ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
