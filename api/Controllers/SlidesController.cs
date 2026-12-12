using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Slides;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/slides")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SlidesController : ControllerBase
{
    private static readonly FileExtensionContentTypeProvider Types = new();
    private bool IsMember => UserClaims.GetSub(User) is Guid sub && sub != Guid.Empty;

    [HttpGet]
    public ActionResult<IReadOnlyList<SlideDeck>> Catalog() =>
        IsMember ? Ok(SlideCatalog.Decks) : Unauthorized();

    [HttpGet("{slug}/document")]
    public IActionResult Document(string slug)
    {
        if (!IsMember) return Unauthorized();
        return ContentFile(SlideCatalog.Document(slug), "text/html; charset=utf-8");
    }

    [HttpGet("{slug}/download/{fileName}")]
    public IActionResult Download(string slug, string fileName, [FromServices] IConfiguration configuration)
    {
        if (!IsMember) return Unauthorized();
        if (!SlideCatalog.IsPublished(slug) ||
            fileName is not ("final.pdf" or "steps.pdf" or "final.pptx" or "steps.pptx"))
            return NotFound();

        var directory = configuration["Slides:ExportDirectory"] ?? "slide-downloads";
        var path = Path.Combine(Path.GetFullPath(directory, AppContext.BaseDirectory), slug, fileName);
        if (!System.IO.File.Exists(path)) return NotFound();

        var suffix = fileName.StartsWith("steps.", StringComparison.Ordinal) ? "-alle-trin" : "";
        var extension = Path.GetExtension(fileName);
        var type = extension == ".pdf" ? "application/pdf" :
            "application/vnd.openxmlformats-officedocument.presentationml.presentation";
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
        return PhysicalFile(path, type, slug + suffix + extension);
    }

    [HttpGet("{slug}/files/{**path}")]
    public IActionResult Asset(string slug, string? path)
    {
        if (!IsMember) return Unauthorized();
        if (string.IsNullOrEmpty(path) || !Types.TryGetContentType(path, out var type) || type == "text/html")
            return NotFound();
        return ContentFile(SlideCatalog.Asset(slug, path), type);
    }

    private IActionResult ContentFile(Stream? stream, string type)
    {
        if (stream is null) return NotFound();
        // The player reads the authenticated response as data. A direct visit must never
        // execute deck HTML or SVG in the platform's security context.
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
        Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
        return File(stream, type);
    }
}
