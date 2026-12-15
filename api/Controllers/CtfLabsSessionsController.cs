using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Ctf.Labs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

public sealed record CtfLabConnection(Guid SessionId, Guid Viewer, string Tool);

[ApiController, Authorize, Route("api/ctf/labs")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CtfLabsSessionsController(CtfLabService labs, CtfLabRunner runner) : ControllerBase
{
    private IActionResult Unavailable() =>
        StatusCode(503, new { error = "Der er ikke forbindelse til miljøserveren. Prøv igen senere." });

    [HttpGet("sessions/{id:guid}")]
    public async Task<IActionResult> Status(Guid id, bool review, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        var access = await labs.Access(sub, id, review, ct);
        return access == null ? NotFound() : Ok(await labs.Status(access, ct));
    }

    [HttpPost("sessions/{id:guid}/{operation}")]
    public async Task<IActionResult> Change(Guid id, string operation, bool review,
        Guid? sessionId, DateTime? expectedExpiry, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        if (!runner.Configured) return Unavailable();
        var access = await labs.Access(sub, id, review, ct);
        if (access == null) return NotFound();
        try
        {
            if (operation == "start")
            {
                if (!await labs.Enqueue(access, sub, ct))
                    return Conflict(new { error = "Sessionen kan ikke starte. Kontrollér tidsfristen, eller prøv igen efter oprydning." });
            }
            else if (operation is "save" or "extend" && sessionId.HasValue)
            {
                if (!await labs.Change(access, sessionId.Value, operation, expectedExpiry, ct))
                    return Conflict(new { error = "Sessionen har ændret sig. Hent den aktuelle status." });
            }
            else return BadRequest();
            return Ok(await labs.Status(access, ct));
        }
        catch (CtfLabUnavailable) { return Unavailable(); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { error = "Sessionen har ændret sig. Prøv igen." }); }
    }

    [HttpPost("open/{sessionId:guid}/{tool}")]
    public async Task<IActionResult> Open(Guid sessionId, string tool, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        if (tool is not ("web" or "terminal")) return NotFound();
        try
        {
            var link = await labs.Ticket(sessionId, sub, tool, ct);
            return link == null ? NotFound() : Ok(link);
        }
        catch (CtfLabUnavailable) { return Unavailable(); }
    }

    [HttpPost("files/{id:guid}")]
    public async Task<IActionResult> Download(Guid id, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        var workspace = await labs.CanDownload(sub, id, ct);
        if (workspace == null) return NotFound();
        try { return Ok(await runner.Open(workspace, sub, "files", ct)); }
        catch (CtfLabUnavailable) { return Unavailable(); }
    }

    // Only the isolated gateway may ask about an existing connection. A LUP token does not suffice.
    [AllowAnonymous, HttpPost("check"), RequestSizeLimit(2048)]
    public async Task<IActionResult> Check(CtfLabConnection request, CancellationToken ct)
    {
        if (!runner.CanCheckAccess(Request.Headers["X-LUP-Lab-Access"].ToString())) return Unauthorized();
        return await labs.CheckConnection(request.SessionId, request.Viewer, request.Tool, ct)
            ? NoContent() : StatusCode(403);
    }
}
