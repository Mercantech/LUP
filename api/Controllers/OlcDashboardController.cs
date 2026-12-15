using System.Security.Cryptography;
using System.Text;
using Mercantec.Tech.Api.Olc;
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
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);
    private readonly ITimeLimitedDataProtector tickets = protection.CreateProtector("LUP.OLC.Dashboard.v1").ToTimeLimitedDataProtector();
    private readonly string? code = config["Olc:DashboardCode"];

    private static byte[] Digest(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    [HttpGet]
    public async Task<IActionResult> Get([FromServices] IOlcFeed feed, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(code)) return StatusCode(503);
        if (!Request.Cookies.TryGetValue(Cookie, out var ticket)) return ForbidAccess();
        try
        {
            var digest = tickets.Unprotect(Convert.FromBase64String(ticket), out _);
            if (!CryptographicOperations.FixedTimeEquals(digest, Digest(code))) return ForbidAccess();
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return ForbidAccess();
        }
        return new JsonResult(await feed.ReadAsync(ct));
    }

    private StatusCodeResult ForbidAccess() => StatusCode(StatusCodes.Status403Forbidden);

    [HttpPost, EnableRateLimiting("olc-code"), RequestSizeLimit(1024)]
    public IActionResult Unlock([FromBody] string input)
    {
        if (string.IsNullOrWhiteSpace(code)) return StatusCode(503);
        var digest = Digest(code);
        if (!CryptographicOperations.FixedTimeEquals(Digest(input), digest)) return ForbidAccess();

        Response.Cookies.Append(Cookie, Convert.ToBase64String(tickets.Protect(digest, Lifetime)),
            new CookieOptions
            {
                HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax,
                Path = "/api/olc", MaxAge = Lifetime, IsEssential = true
            });
        return NoContent();
    }
}
