using System.Security.Cryptography;
using System.Text;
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
    private const string Message = "Her kommer OLC-dashboardet om lidt!";
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);
    private readonly ITimeLimitedDataProtector tickets = protection.CreateProtector("LUP.OLC.Dashboard.v1").ToTimeLimitedDataProtector();
    private readonly string? code = config["Olc:DashboardCode"];

    private static byte[] Digest(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    [HttpGet]
    public IActionResult Get()
    {
        if (string.IsNullOrWhiteSpace(code)) return StatusCode(503);
        if (!Request.Cookies.TryGetValue(Cookie, out var ticket)) return ForbidAccess();
        try
        {
            var digest = tickets.Unprotect(Convert.FromBase64String(ticket), out _);
            if (CryptographicOperations.FixedTimeEquals(digest, Digest(code))) return new JsonResult(Message);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            // Expired or malformed tickets require a fresh code.
        }
        return ForbidAccess();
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
        return new JsonResult(Message);
    }
}
