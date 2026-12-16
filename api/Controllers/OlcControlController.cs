using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Olc;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/olc/control")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class OlcControlController(OlcDisplayStore store, TimeProvider clock) : ControllerBase
{
    private bool CanControl => UserClaims.IsTeacher(User) && UserClaims.GetSub(User) is Guid sub && sub != Guid.Empty;

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        if (!CanControl) return Forbid();
        return Ok(await store.ReadAsync(ct));
    }

    [HttpPut, RequestSizeLimit(4096)]
    public async Task<IActionResult> Put(OlcDisplaySettings settings, CancellationToken ct)
    {
        if (!CanControl) return Forbid();
        if (settings.Theme is not ("local" or "month" or "system" or "light" or "dark" or "christmas"
            or "newyear" or "hacker" or "arcade" or "birthday" or "valentine" or "easter"))
            return BadRequest(new { error = "Vælg et tema fra LUP." });
        if (!settings.ShowSchedule && !settings.ShowTeachers && !settings.ShowDeployments)
            return BadRequest(new { error = "Vælg mindst ét panel." });
        if (settings.PageSeconds is not (10 or 15 or 30 or 60))
            return BadRequest(new { error = "Vælg 10, 15, 30 eller 60 sekunder mellem sideskift." });
        if (settings.Revision is < 0 or long.MaxValue)
            return BadRequest(new { error = "Hent de aktuelle indstillinger igen." });
        if (settings.Message is { } text && (text.Length > 140 || text.Any(c => char.IsControl(c) || c is '<' or '>')))
            return BadRequest(new { error = "Skriv højst 140 tegn på én linje uden vinkelparenteser." });
        var message = string.IsNullOrWhiteSpace(settings.Message) ? null : settings.Message.Trim();
        var until = message is null ? null : settings.MessageUntil?.ToUniversalTime();
        if (until <= clock.GetUtcNow())
            return BadRequest(new { error = "Vælg et udløbstidspunkt i fremtiden." });

        var saved = await store.TrySaveAsync(settings with { Message = message, MessageUntil = until }, ct);
        return saved is null ? Conflict(await store.ReadAsync(ct)) : Ok(saved);
    }
}
