using System.Text.Json;
using Mercantec.Tech.Api.Ctf;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Storage;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

public sealed partial class CtfWorkshopController
{
    private const int UploadLimit = 100 * 1024 * 1024;

    [HttpPost("materials")]
    [RequestSizeLimit(UploadLimit + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = UploadLimit + 1024 * 1024)]
    public async Task<IActionResult> Upload(IFormFile? file, CancellationToken ct)
    {
        if (Subject is not Guid sub) return Unauthorized();
        if (!storage.IsConfigured) return StatusCode(503, new { error = "Fillageret er ikke tilgængeligt." });
        if (file is null || file.Length is < 1 or > UploadLimit) return Invalid("Vælg en fil på højst 100 MiB.");
        var name = Path.GetFileName(file.FileName.Replace('\\', '/')).Trim();
        if (name.Length is 0 or > 240 || name.Any(char.IsControl) || FileTypePolicy.Classify(name) is not { } type)
            return Invalid("Vælg et understøttet filformat, eller pak filen som ZIP.");
        if (type.Kind == "image")
        {
            await using var validation = file.OpenReadStream();
            var header = new byte[32];
            var count = await validation.ReadAtLeastAsync(header, header.Length, false, ct);
            if (!NotionMediaPolicy.MatchesSignature(name, header.AsSpan(0, count)))
                return Invalid("Vælg en gyldig PNG, JPEG, GIF eller WebP.");
        }
        var asset = new CtfWorkshopAsset { Id = Guid.NewGuid(), AuthorSub = sub, Name = name,
            ContentType = type.Mime, Size = file.Length, CreatedAtUtc = DateTime.UtcNow };
        var key = CtfWorkshopContent.StorageKey(asset.Id);
        await using var content = file.OpenReadStream();
        await storage.PutAsync(key, content, asset.ContentType, ct);
        try
        {
            db.CtfWorkshopAssets.Add(asset);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await storage.DeleteAsync(key, CancellationToken.None);
            throw;
        }
        return Ok(new CtfWorkshopUpload(asset.Id, asset.Name));
    }

    [AllowAnonymous, HttpGet("material")]
    public async Task<IActionResult> Material([FromQuery] string? ticket, CancellationToken ct)
    {
        var access = CtfWorkshopContent.ReadTicket(HttpContext, ticket, protection);
        if (access == null) return Unauthorized();
        if (access.Preview)
        {
            if (access.OwnerId != access.Sub || !await Current.AnyAsync(v => v.Id == access.VersionId &&
                (v.AuthorSub == access.Sub || v.State == "review" && v.ReviewerSub == access.Sub), ct)) return NotFound();
        }
        else if (!await CtfAccess.CanReadVersionAsync(db, access.Sub, access.VersionId, ct, access.OwnerId)) return NotFound();

        var version = await db.CtfVersions.AsNoTracking().SingleOrDefaultAsync(v => v.Id == access.VersionId, ct);
        if (version == null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        if (access.AssetId is not Guid assetId)
            return version is { Dynamic: true, Template: "csv" }
                ? File(CtfWorkshopContent.Csv(version, access.OwnerId), "text/csv", "målinger.csv") : NotFound();
        if (!JsonSerializer.Deserialize<Guid[]>(version.AssetsJson)!.Contains(assetId)) return NotFound();
        var asset = await db.CtfWorkshopAssets.AsNoTracking().SingleOrDefaultAsync(a => a.Id == assetId &&
            a.AuthorSub == version.AuthorSub, ct);
        if (asset == null || !storage.IsConfigured) return NotFound();
        var stored = await storage.GetAsync(CtfWorkshopContent.StorageKey(assetId), ct);
        if (stored == null) return NotFound();
        if (stored.Owner is not null) Response.RegisterForDispose(stored.Owner);
        return asset.ContentType.StartsWith("image/", StringComparison.Ordinal)
            ? File(stored.Content, asset.ContentType) : File(stored.Content, asset.ContentType, asset.Name);
    }
}
