using System.Globalization;
using System.Net;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/badge-proofs"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class BadgeProofsController(AppDbContext db) : ControllerBase
{
    private static readonly string[] Academic = BadgeCatalog.All.Where(b => b.Levels > 1).Select(b => b.Id).ToArray();

    [HttpPut("{award:guid}/sharing")]
    public async Task<IActionResult> Publish(Guid award, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid owner) return Unauthorized();
        var eligible = db.AccountBadges.Where(b => b.Id == award && b.UserSub == owner && b.Status == "earned"
            && b.ReviewerSub != null && Academic.Contains(b.BadgeId));
        var token = Guid.NewGuid();
        var name = UserClaims.EditorName(User);
        await eligible.Where(b => b.ShareToken == null).ExecuteUpdateAsync(s => s
            .SetProperty(b => b.ShareToken, token).SetProperty(b => b.SharedName, name), ct);
        var shared = await eligible.Select(b => b.ShareToken).SingleOrDefaultAsync(ct);
        return shared is Guid id ? Ok(id) : NotFound();
    }

    [HttpDelete("{award:guid}/sharing")]
    public async Task<IActionResult> Unpublish(Guid award, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid owner) return Unauthorized();
        var rows = await db.AccountBadges.Where(b => b.Id == award && b.UserSub == owner)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.ShareToken, (Guid?)null).SetProperty(b => b.SharedName, (string?)null), ct);
        return rows == 1 ? NoContent() : NotFound();
    }

    [AllowAnonymous, HttpGet("{token:guid}")]
    public async Task<IActionResult> Proof(Guid token, CancellationToken ct)
    {
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var award = await db.AccountBadges.AsNoTracking().Where(b => b.ShareToken == token && b.Status == "earned")
            .Select(b => new { b.BadgeId, b.Rank, b.Evidence, b.UpdatedUtc, b.SharedName }).SingleOrDefaultAsync(ct);
        if (award is null || BadgeCatalog.Find(award.BadgeId) is not { } badge) return NotFound();
        var title = WebUtility.HtmlEncode(badge.Name);
        var name = WebUtility.HtmlEncode(award.SharedName);
        var evidence = WebUtility.HtmlEncode(award.Evidence);
        var day = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(award.UpdatedUtc, DateTimeKind.Utc),
            TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen")).ToString("d. MMMM yyyy", CultureInfo.GetCultureInfo("da-DK"));
        return Content($"""
            <!doctype html><html lang="da"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
            <title>{title} · Badgebevis fra LUP</title><meta property="og:title" content="{title} · Badgebevis fra LUP">
            <meta property="og:description" content="Niveau {award.Rank} · Godkendt {day}"><link rel="stylesheet" href="/css/badge-proof.css"></head>
            <body><main><a href="/">LUP</a><article><img width="120" height="124" alt="" src="/images/badges/{badge.Id}-{award.Rank}.svg">
            <p>Badgebevis · Niveau {award.Rank} af {badge.Levels}</p><h1>{title}</h1><strong>{name}</strong>
            <p>Godkendt af en underviser den {day}.</p><h2>Elevens grundlag for tildelingen</h2><blockquote>{evidence}</blockquote>
            <a href="/badges/{badge.Id}">Se kravene til {title}</a></article></main></body></html>
            """, "text/html; charset=utf-8");
    }
}
