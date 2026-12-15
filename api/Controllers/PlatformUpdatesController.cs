using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Ctf;
using Mercantec.Tech.Api.Updates;
using Mercantec.Tech.Api.Updates.Automation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/platform-updates")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PlatformUpdatesController(PlatformUpdatesFeed feed, PlatformUpdatesAutomationStore? automated = null,
    CtfAvailability? ctf = null) : ControllerBase
{
    [HttpGet]
    public IActionResult List([FromQuery] bool includeText = false)
    {
        NoStore();
        if (User.Identity?.IsAuthenticated != true || UserClaims.GetSub(User) is null) return Unauthorized();
        if (!UserClaims.IsTeacher(User)) return Forbid();
        var automatic = automated?.Entries ?? [];
        var automaticIds = automatic.Select(update => update.Id).ToHashSet(StringComparer.Ordinal);
        var originals = feed.Entries.ToDictionary(update => update.Id, StringComparer.Ordinal);
        var entries = automatic.Select(update => originals.TryGetValue(update.Id, out var original)
                ? update with
                {
                    Authors = original.Authors.Concat(update.Authors).Distinct(StringComparer.Ordinal).ToArray(),
                    Link = update.Link ?? (update.Date == original.Date ? original.Link : null),
                    After = update.After ?? (update.Date == original.Date ? original.After : null),
                    Before = update.After is null && update.Date == original.Date ? original.Before : update.Before
                }
                : update)
            .Concat(feed.Entries.Where(update => !automaticIds.Contains(update.Id)))
            .Select(feed.ApplyReviewedCopy)
            .Where(update => ctf?.Enabled != false || (update.Id != "ctf-platform" && update.Link?.Path != "/ctf"))
            .Where(update => includeText || update.After is not null)
            .OrderByDescending(update => update.Date).ToArray();
        return Ok(entries);
    }

    [HttpGet("images/{id}")]
    public IActionResult Image(string id)
    {
        NoStore();
        if (User.Identity?.IsAuthenticated != true || UserClaims.GetSub(User) is null) return Unauthorized();
        if (!UserClaims.IsTeacher(User)) return Forbid();
        var generated = automated?.OpenImage(id);
        if (generated is not null)
        {
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(generated.Content, generated.ContentType);
        }
        var content = feed.OpenImage(id);
        if (content is null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(content, "image/webp");
    }

    private void NoStore() => Response.Headers.CacheControl = "no-store";
}
