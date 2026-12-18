using System.Security.Cryptography;
using System.Text;
using Mercantec.Tech.Api.Emojis;
using Mercantec.Tech.Api.Olc;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, AllowAnonymous, Route("api/olc/dashboard")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class OlcDashboardController(IConfiguration config, IDataProtectionProvider protection) : ControllerBase
{
    private const string Cookie = "lup-olc";
    private const string ScreenCookie = "lup-olc-screen";
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);
    private readonly ITimeLimitedDataProtector tickets = protection.CreateProtector("LUP.OLC.Dashboard.v1").ToTimeLimitedDataProtector();
    private readonly ITimeLimitedDataProtector temporaryTickets = protection.CreateProtector("LUP.OLC.Temporary.v1").ToTimeLimitedDataProtector();
    private readonly ITimeLimitedDataProtector identities = protection.CreateProtector("LUP.OLC.Screen.v1").ToTimeLimitedDataProtector();
    private readonly EmojiContentTickets emojiTickets = new(protection);
    private readonly string? code = config["Olc:DashboardCode"];

    private static byte[] Digest(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    [HttpGet]
    public async Task<IActionResult> Get([FromServices] IOlcFeed feed, CancellationToken ct)
    {
        if (CheckAccess() is { } denied) return denied;
        return new JsonResult(await feed.ReadAsync(ct));
    }

    [HttpGet("settings")]
    public async Task<IActionResult> Settings([FromServices] OlcDisplayStore store, CancellationToken ct)
    {
        if (CheckAccess() is { } denied) return denied;
        var settings = await store.ReadForScreenAsync(ct);
        if (settings.Extras is not { } extras) return new JsonResult(settings);

        // The teacher can keep a URL or label for later without sharing it with a code-authorized screen.
        var defaults = new OlcExtras();
        if (extras.Audio is not { Enabled: true })
            extras = extras with { Audio = null };
        if (!extras.ShowQr)
            extras = extras with { QrUrl = defaults.QrUrl, QrTitle = defaults.QrTitle };
        if (!extras.ShowTimer)
            extras = extras with
            {
                TimerTitle = defaults.TimerTitle, TimerMinutes = defaults.TimerMinutes,
                TimerEnd = null, PausedSeconds = null
            };
        return new JsonResult(settings with { Extras = extras });
    }

    [HttpGet("message-emojis")]
    public async Task<IActionResult> MessageEmojis([FromServices] OlcDisplayStore store, CancellationToken ct)
    {
        if (CheckAccess() is { } denied) return denied;
        return new JsonResult(await store.ReadMessageEmojisAsync(emojiTickets, ct));
    }

    [HttpPost("heartbeat"), RequestSizeLimit(1024)]
    public async Task<IActionResult> Heartbeat(OlcHeartbeat heartbeat, [FromServices] OlcScreenStore screens, CancellationToken ct)
    {
        if (CheckAccess(out var ticket) is { } denied) return denied;
        if (!OlcDisplayStore.SupportsTheme(heartbeat.Theme) || heartbeat.Revision < 0
            || heartbeat.Width is < 1 or > 32768 || heartbeat.Height is < 1 or > 32768)
            return BadRequest(new { error = "Ugyldige skærmoplysninger." });

        var id = ScreenId(ticket);
        var screen = await screens.RecordAsync(id, heartbeat, ct);
        return screen is null ? StatusCode(StatusCodes.Status429TooManyRequests) : Ok(screen);
    }

    private Guid ScreenId(byte[] ticket)
    {
        var id = Guid.Empty;
        if (Request.Cookies.TryGetValue(ScreenCookie, out var identity))
        {
            try
            {
                var bytes = identities.Unprotect(Convert.FromBase64String(identity), out var expiry);
                if (bytes.Length == 16) id = new Guid(bytes);
                if (id != Guid.Empty && expiry > DateTimeOffset.UtcNow.Add(OlcScreenStore.Retention).AddDays(-1))
                    return id;
            }
            catch (Exception ex) when (ex is FormatException or CryptographicException) { }
        }

        // The encrypted server-issued ticket has fresh randomness for every unlock.
        // Two tabs racing their first heartbeat derive the same opaque ID. Later
        // unlocks keep that ID via the separate protected cookie, which grants no access.
        if (id == Guid.Empty)
        {
            var seed = SHA256.HashData(ticket);
            id = new Guid(seed.AsSpan(0, 16));
        }
        Response.Cookies.Append(ScreenCookie, Convert.ToBase64String(identities.Protect(id.ToByteArray(), OlcScreenStore.Retention)),
            new CookieOptions
            {
                HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax,
                Path = "/api/olc/dashboard/heartbeat", MaxAge = OlcScreenStore.Retention, IsEssential = true
            });
        return id;
    }

    private StatusCodeResult? CheckAccess() => CheckAccess(out _);

    private StatusCodeResult? CheckAccess(out byte[] ticket)
    {
        ticket = [];
        if (string.IsNullOrWhiteSpace(code)) return StatusCode(503);

        // Separate protection purposes keep 90-day HttpOnly cookies out of the header flow.
        var authorization = Request.Headers.Authorization.ToString();
        var temporary = authorization.StartsWith("Olc ", StringComparison.OrdinalIgnoreCase);
        var encoded = temporary ? authorization[4..] : Request.Cookies[Cookie];
        if (string.IsNullOrEmpty(encoded)) return ForbidAccess();
        try
        {
            ticket = Convert.FromBase64String(encoded);
            var digest = (temporary ? temporaryTickets : tickets).Unprotect(ticket, out _);
            if (!CryptographicOperations.FixedTimeEquals(digest, Digest(code))) return ForbidAccess();
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return ForbidAccess();
        }
        return null;
    }

    private StatusCodeResult ForbidAccess() => StatusCode(StatusCodes.Status403Forbidden);

    [HttpPost, EnableRateLimiting("olc-code"), RequestSizeLimit(1024)]
    public IActionResult Unlock([FromBody] string input, [FromQuery] bool temporary = false)
    {
        if (string.IsNullOrWhiteSpace(code)) return StatusCode(503);
        var digest = Digest(code);
        if (!CryptographicOperations.FixedTimeEquals(Digest(input), digest)) return ForbidAccess();

        if (temporary)
        {
            var expires = DateTimeOffset.UtcNow.AddHours(24);
            return new JsonResult(new OlcDashboardSession
            {
                Ticket = Convert.ToBase64String(temporaryTickets.Protect(digest, expires)),
                ExpiresAt = expires
            });
        }

        Response.Cookies.Append(Cookie, Convert.ToBase64String(tickets.Protect(digest, Lifetime)),
            new CookieOptions
            {
                HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax,
                Path = "/api/olc", MaxAge = Lifetime, IsEssential = true
            });
        return NoContent();
    }
}
