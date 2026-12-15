using System.Security.Cryptography;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Ctf;
using Mercantec.Tech.Api.Ctf.Labs;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Storage;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/ctf/labs")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CtfLabsController(AppDbContext db, IConfiguration config, IObjectStorage storage,
    CtfLabRunner runner, CtfLabService labs) : ControllerBase
{
    private static string ArchivePath(Guid id) => $"ctf/review/{id:N}/source.zip";

    [HttpGet]
    public async Task<IActionResult> Overview(CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        var manager = CtfAccess.IsManager(config, sub);
        var versions = await db.CtfLabVersions.AsNoTracking()
            .Where(x => manager || x.OwnerSub == sub || x.State == "approved")
            .OrderByDescending(x => x.SubmittedUtc).ToListAsync(ct);
        var items = versions.Select(x =>
        {
            var details = manager || x.OwnerSub == sub;
            return new CtfLabInfo(x.Id, x.Title, x.Description, x.State, x.OwnerSub == sub, x.SubmittedUtc,
                details ? x.GitHubCommit : null, details ? x.ArchiveSha256 : null,
                (x.State == "approved" ? x.ApprovedDomains : x.RequestedDomains).Split(',', StringSplitOptions.RemoveEmptyEntries),
                details ? x.Feedback : null, details ? x.ImageDigest : null);
        }).ToArray();
        var p = await db.CtfLabPolicies.AsNoTracking().SingleAsync(ct);
        var sessions = db.CtfLabSessions.AsNoTracking();
        var active = manager ? await sessions.CountAsync(x => x.State != "stopped" && x.State != "queued", ct) : 0;
        var waiting = manager ? await sessions.CountAsync(x => x.State == "queued", ct) : 0;
        var failures = manager ? await sessions.CountAsync(x => x.SaveFailed, ct) : 0;
        var accessible = await labs.AccessibleFiles(sub, p, ct);
        return Ok(new CtfLabOverview(runner.Configured, storage.IsConfigured, items, manager ? p : null, active, waiting, failures, accessible));
    }

    [HttpPut("settings")]
    public async Task<IActionResult> Configure(CtfLabSettings request, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        if (!CtfAccess.IsManager(config, sub)) return Forbid();
        if (!CtfLabRules.ValidSettings(request)) return BadRequest(new { error = "Kontrollér indstillingerne. Varslet skal være kortere end levetiden, og kopiering skal ske inden udløb." });
        var settings = await db.CtfLabPolicies.SingleAsync(ct);
        db.Entry(settings).CurrentValues.SetValues(request);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("versions")]
    [RequestSizeLimit(CtfLabRules.MaxArchive + 65536)]
    [RequestFormLimits(MultipartBodyLengthLimit = CtfLabRules.MaxArchive, ValueLengthLimit = 4096)]
    public async Task<IActionResult> Submit([FromForm] string title, [FromForm] string description,
        [FromForm] string? gitHubCommit, [FromForm] string? domains, IFormFile? archive, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        if (string.IsNullOrWhiteSpace(title) || title.Length > 120 || title.Any(char.IsControl)
            || string.IsNullOrWhiteSpace(description) || description.Length > 2000)
            return BadRequest(new { error = "Udfyld titel og beskrivelse." });
        if (!CtfLabRules.TryDomains(domains, out var requested))
            return BadRequest(new { error = "Angiv højst ti præcise, offentlige domænenavne uden protokol, sti eller jokertegn." });
        gitHubCommit = gitHubCommit?.Trim();
        if (archive is null ? !CtfLabRules.ValidCommit(gitHubCommit) : !string.IsNullOrEmpty(gitHubCommit))
            return BadRequest(new { error = "Angiv et link til et konkret GitHub-commit med alle 40 tegn eller vælg en ZIP-fil." });
        if (await db.CtfLabVersions.CountAsync(v => v.OwnerSub == sub && v.State == "pending", ct) >= 20)
            return Conflict(new { error = "Du har allerede 20 miljøer til vurdering. Afvent en afgørelse, før du indsender flere." });

        var version = new CtfLabVersion
        {
            Title = title.Trim(), Description = description.Trim(), OwnerSub = sub, SubmittedUtc = DateTime.UtcNow,
            GitHubCommit = archive == null ? gitHubCommit : null, RequestedDomains = string.Join(',', requested)
        };
        if (archive != null)
        {
            if (!storage.IsConfigured) return StatusCode(503, new { error = "Fillageret er ikke konfigureret." });
            if (archive.Length is <= 0 or > CtfLabRules.MaxArchive)
                return BadRequest(new { error = "ZIP-filen skal fylde højst 20 MB." });
            await using var source = archive.OpenReadStream();
            if (!CtfLabRules.ValidZip(source)) return BadRequest(new { error = CtfLabRules.InvalidArchive });
            version.ArchiveSha256 = Convert.ToHexStringLower(await SHA256.HashDataAsync(source, ct));
            source.Position = 0;
            await storage.PutAsync(ArchivePath(version.Id), source, "application/zip", ct);
        }
        try
        {
            db.CtfLabVersions.Add(version);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            if (archive != null) await storage.DeleteAsync(ArchivePath(version.Id), CancellationToken.None);
            throw;
        }
        return Ok(new { id = version.Id });
    }

    [HttpGet("versions/{id:guid}/archive")]
    public async Task<IActionResult> Archive(Guid id, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        if (!CtfAccess.IsManager(config, sub)) return Forbid();
        if (!await db.CtfLabVersions.AnyAsync(x => x.Id == id && x.ArchiveSha256 != null, ct)) return NotFound();
        var archive = await storage.GetAsync(ArchivePath(id), ct);
        if (archive is null) return NotFound();
        Response.RegisterForDisposeAsync(archive);
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(archive.Content, "application/octet-stream", $"ctf-{id:N}.zip");
    }

    [HttpPost("versions/{id:guid}/review")]
    public async Task<IActionResult> Review(Guid id, CtfLabApproval decision, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        if (!CtfAccess.IsManager(config, sub)) return Forbid();
        var version = await db.CtfLabVersions.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (version == null) return NotFound();
        if (version.State != "pending") return Conflict(new { error = "Miljøet er allerede vurderet." });
        if (decision.Feedback is null or { Length: > 2000 } || !decision.Approved && string.IsNullOrWhiteSpace(decision.Feedback))
            return BadRequest(new { error = "Skriv kort, hvad der skal rettes." });
        if (decision.Approved)
        {
            if (!CtfLabRules.ValidDigest(decision.ImageDigest?.Trim()))
                return BadRequest(new { error = "Angiv det testede images SHA-256-digest." });
            if (decision.Domains == null || !CtfLabRules.TryDomains(string.Join(',', decision.Domains), out var allowed)
                || allowed.Except(version.RequestedDomains.Split(',')).Any())
                return BadRequest(new { error = "Kun tjenester på den indsendte liste kan godkendes." });
            version.ApprovedDomains = string.Join(',', allowed);
            version.ImageDigest = decision.ImageDigest!.Trim();
        }
        version.State = decision.Approved ? "approved" : "rejected";
        version.ReviewedBySub = sub;
        version.ReviewedUtc = DateTime.UtcNow;
        version.Feedback = decision.Feedback.Trim();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { error = "Miljøet er allerede vurderet." }); }
        return NoContent();
    }
}
