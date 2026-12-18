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

    [HttpGet("screens")]
    public async Task<IActionResult> Screens([FromServices] OlcScreenStore screens, CancellationToken ct)
    {
        if (!CanControl) return Forbid();
        return Ok(await screens.ListAsync(ct));
    }

    [HttpPut("screens/{id:guid}"), RequestSizeLimit(1024)]
    public async Task<IActionResult> Rename(Guid id, OlcScreenName input, [FromServices] OlcScreenStore screens, CancellationToken ct)
    {
        if (!CanControl) return Forbid();
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 48
            || input.Name.Any(c => char.IsControl(c) || c is '<' or '>'))
            return BadRequest(new { error = "Skriv et skærmnavn på 1–48 tegn uden linjeskift eller vinkelparenteser." });
        var saved = await screens.RenameAsync(id, input.Name.Trim(), ct);
        return saved is null ? NotFound() : Ok(saved);
    }

    [HttpPut, RequestSizeLimit(8192)]
    public async Task<IActionResult> Put(OlcDisplaySettings settings, CancellationToken ct)
    {
        if (!CanControl) return Forbid();
        if (!OlcDisplayStore.SupportsTheme(settings.Theme))
            return BadRequest(new { error = "Vælg et tema fra LUP." });
        if (!Enum.GetValues<OlcPanel>().Any(p => settings.Visible(p) && (p != OlcPanel.Message || settings.MessageUntil is null)))
            return BadRequest(new { error = "Vælg mindst én komponent, der bliver på skærmen." });
        if (settings.Extras?.Audio?.IsValid() == false)
            return BadRequest(new { error = "Vælg en skærm, en lydstyrke på 1–100 % og en gyldig lydkilde." });
        if (settings.Extras?.IsValid() == false)
            return BadRequest(new { error = "Tjek tekststørrelsen, timeren, overskrifterne og QR-kodens HTTPS-adresse." });
        if (settings.PageSeconds is not (10 or 15 or 30 or 60))
            return BadRequest(new { error = "Vælg 10, 15, 30 eller 60 sekunder mellem sideskift." });
        if (settings.DeploymentCount is < 1 or > OlcDeployments.MaximumCount || settings.ScheduleCount is < 1 or > 6)
            return BadRequest(new { error = "Vælg mellem 1 og 12 deployments og mellem 1 og 6 hold pr. side." });
        if (settings.Layout?.IsValid(settings) == false)
            return BadRequest(new { error = "Placér alle synlige komponenter på skærmen uden overlap." });
        if (settings.Revision is < 0 or long.MaxValue)
            return BadRequest(new { error = "Hent de aktuelle indstillinger igen." });
        if (settings.Message is { } text && (text.Length > 140 || text.Any(c => char.IsControl(c) || c is '<' or '>')))
            return BadRequest(new { error = "Skriv højst 140 tegn på én linje uden vinkelparenteser." });
        var message = string.IsNullOrWhiteSpace(settings.Message) ? null : settings.Message.Trim();
        var until = message is null ? null : settings.MessageUntil?.ToUniversalTime();
        if (until <= clock.GetUtcNow())
            return BadRequest(new { error = "Vælg et udløbstidspunkt i fremtiden." });

        if (settings.Extras is { } extras)
        {
            // Resolve timer commands against the same revision that the atomic save will check.
            var current = await store.ReadAsync(ct);
            if (settings.Revision != current.Revision) return Conflict(current);
            var resolved = ResolveTimer(extras, current.Extras, clock.GetUtcNow());
            if (resolved is null)
                return BadRequest(new { error = extras.TimerAction switch
                {
                    "pause" => "Kun en igangværende timer kan sættes på pause.",
                    "resume" => "Kun en timer på pause kan fortsætte.",
                    "start" => "Vælg timeren, før den startes.",
                    _ => "Start timeren igen for at ændre varigheden."
                } });
            settings = settings with { Extras = resolved };
        }

        var saved = await store.TrySaveAsync(settings with { Message = message, MessageUntil = until }, ct);
        return saved is null ? Conflict(await store.ReadAsync(ct)) : Ok(saved);
    }

    // Deadlines and remaining seconds are server-owned, never taken from the editor's clock.
    private static OlcExtras? ResolveTimer(OlcExtras next, OlcExtras? current, DateTimeOffset now)
    {
        var reset = next with { TimerEnd = null, PausedSeconds = null, TimerAction = null };
        if (!next.ShowTimer) return next.TimerAction is null or "reset" ? reset : null;
        if (next.TimerAction == "reset") return reset;
        if (next.TimerAction == "start") return reset with { TimerEnd = now.AddMinutes(next.TimerMinutes) };
        if (current is not { ShowTimer: true }) return next.TimerAction is null ? reset : null;
        if (current.TimerMinutes != next.TimerMinutes && (current.TimerEnd is not null || current.PausedSeconds is not null))
            return null;

        return next.TimerAction switch
        {
            null => reset with { TimerEnd = current.TimerEnd, PausedSeconds = current.PausedSeconds },
            "pause" when current.TimerEnd is { } end && end > now =>
                reset with { PausedSeconds = Math.Min(current.TimerMinutes * 60, (int)Math.Ceiling((end - now).TotalSeconds)) },
            "resume" when current.PausedSeconds is { } seconds => reset with { TimerEnd = now.AddSeconds(seconds) },
            _ => null
        };
    }
}
