using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Emojis;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Api.Notion;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/notion/collections")]
public sealed partial class NotionCollectionsController(AppDbContext db, CourseAccess courses, Mercantec.Tech.Api.Drawings.DrawingService? drawings = null) : ControllerBase
{
    private readonly NotionAccess access = new(db, courses);

    [HttpPatch("{id:guid}/icon")]
    public async Task<IActionResult> SetIcon(Guid id, SetNotebookIcon input, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid) return Unauthorized();
        var collection = await db.NotionCollections.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        if (collection is null || !await access.CanManageScopeAsync(collection.HoldId, User, ct)) return NotFound();
        if (!await NotebookIcon.IsAvailableAsync(db, input.IconEmojiId, ct))
            return BadRequest(new { error = "invalid_icon" });
        var updated = await db.NotionCollections.Where(c => c.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.IconEmojiId, input.IconEmojiId), ct);
        if (updated == 0) return NotFound();
        Response.Headers.CacheControl = "no-store";
        return NoContent();
    }

    [HttpPatch("{id:guid}/slug")]
    public async Task<IActionResult> SetSlug(Guid id, SetNotionCollectionSlug input, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid) return Unauthorized();
        var collection = await db.NotionCollections.SingleOrDefaultAsync(c => c.Id == id, ct);
        if (collection is null || !await access.CanManageScopeAsync(collection.HoldId, User, ct)) return NotFound();

        var slug = NotesRoutes.NormalizeSlug(input.Slug);
        if (slug is not null && !NotesRoutes.IsValidSlug(slug)) return InvalidSlug();
        if (await SlugInUse(slug, id, ct)) return SlugConflict();

        collection.Slug = slug;
        if (!await SaveSlugChanges(ct)) return SlugConflict();
        Response.Headers.CacheControl = "private, no-store";
        return Ok(new SetNotionCollectionSlug(collection.Slug));
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct, bool publishedOnly = false, bool includeStandaloneRoots = false)
    {
        if (UserClaims.GetSub(User) is not Guid) return Unauthorized();
        Response.Headers.CacheControl = "private, no-store";
        var collections = await ReadCollections(null, null, publishedOnly, ct);
        if (!includeStandaloneRoots) return Ok(collections);

        var manageable = access.ManageablePages(User).Select(p => p.Id);
        var roots = await access.ReadablePages(User, publishedOnly).AsNoTracking()
            .Where(p => p.CollectionId == null && p.ParentPageId == null)
            .Select(p => new
            {
                p.Id, p.HoldId, p.Title, p.PublishedTitle, p.UpdatedAtUtc, p.PublishedEditedAtUtc, p.PublishedAtUtc,
                p.LastEditedByName, p.PublishedEditorName, p.CoverId, p.PublishedCoverId,
                p.IconEmojiId, p.PublishedIconEmojiId,
                CanEdit = !publishedOnly && manageable.Contains(p.Id),
                HoldName = db.Hold.Where(h => h.Id == p.HoldId).Select(h => h.Name).FirstOrDefault()
            }).ToArrayAsync(ct);
        return Ok(collections.Concat(roots.Select(p => new NotionCollectionView(
            p.Id, p.Id, p.CanEdit ? p.Title : p.PublishedTitle!, p.HoldId, p.HoldName, false,
            p.CanEdit ? p.UpdatedAtUtc : p.PublishedEditedAtUtc ?? p.PublishedAtUtc!.Value,
            IconEmojiId: p.CanEdit ? p.IconEmojiId : p.PublishedIconEmojiId,
            LastEditedByName: p.CanEdit ? p.LastEditedByName : p.PublishedEditorName,
            CoverId: p.CanEdit ? p.CoverId : p.PublishedCoverId, IsStandaloneRoot: true)))
            .OrderBy(p => p.Title).ToArray());
    }

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Get(Guid id, CancellationToken ct, bool publishedOnly = false) =>
        GetCollection(id, null, publishedOnly, ct);

    [HttpGet("by-slug/{slug}")]
    public Task<IActionResult> GetBySlug(string slug, CancellationToken ct, bool publishedOnly = false)
    {
        var normalized = NotesRoutes.NormalizeSlug(slug);
        return normalized is not null && NotesRoutes.IsValidSlug(normalized)
            ? GetCollection(null, normalized, publishedOnly, ct)
            : Task.FromResult<IActionResult>(NotFound());
    }

    private async Task<IActionResult> GetCollection(Guid? id, string? slug, bool publishedOnly, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid) return Unauthorized();
        var collection = (await ReadCollections(id, slug, publishedOnly, ct)).SingleOrDefault();
        Response.Headers.CacheControl = "private, no-store";
        return collection is null ? NotFound() : Ok(collection);
    }

    private async Task<NotionCollectionView[]> ReadCollections(Guid? id, string? slug, bool publishedOnly, CancellationToken ct)
    {
        var manageable = await courses.AccessibleHolds(User, true).Select(h => h.Id).ToArrayAsync(ct);
        var teacher = !publishedOnly && UserClaims.IsTeacher(User);
        var scope = db.NotionCollections.AsNoTracking()
            .Where(c => (id == null || c.Id == id) && (slug == null || c.Slug == slug));
        var pageQuery = access.ReadablePages(User, publishedOnly).AsNoTracking()
            .Where(p => p.CollectionId != null && scope.Any(c => c.Id == p.CollectionId));
        var visible = access.ReadableCollections(User, publishedOnly).Select(c => c.Id);
        var collections = await scope.Where(c => visible.Contains(c.Id))
            .Select(c => new { c.Id, c.HoldId, c.CreatedAtUtc, c.Title, c.PublishedTitle, c.IconEmojiId, c.Slug, c.CoverId, c.WholePublishedBySub,
                HasActiveRoot = db.NotionPages.Any(p => p.Id == c.Id),
                HoldName = db.Hold.Where(h => h.Id == c.HoldId).Select(h => h.Name).FirstOrDefault() }).ToArrayAsync(ct);
        var pages = await pageQuery.Select(p => new { p.Id, p.CollectionId, p.ParentPageId, p.SortOrder, p.Title, p.PublishedTitle,
            p.UpdatedAtUtc, p.PublishedAtUtc, p.LastEditedByName, p.PublishedEditedAtUtc, p.PublishedEditorName }).ToArrayAsync(ct);
        var byCollection = pages.ToLookup(p => p.CollectionId);
        return collections.Select(c =>
        {
            var group = byCollection[c.Id];
            var manage = !publishedOnly && (c.HoldId is Guid hold ? manageable.Contains(hold) : teacher);
            var root = group.FirstOrDefault(p => p.Id == c.Id);
            var first = root ?? group.OrderBy(p => p.ParentPageId is not null).ThenBy(p => p.SortOrder ?? int.MaxValue)
                .ThenBy(p => manage ? p.Title : p.PublishedTitle).ThenBy(p => p.Id).FirstOrDefault();
            var title = manage ? root?.Title ?? c.Title : root?.PublishedTitle ?? (c.HasActiveRoot ? null : c.PublishedTitle);
            var latest = group.OrderByDescending(p => manage ? p.UpdatedAtUtc : p.PublishedEditedAtUtc ?? p.PublishedAtUtc)
                .ThenBy(p => p.Id).FirstOrDefault();
            var updated = manage ? latest?.UpdatedAtUtc : latest?.PublishedEditedAtUtc ?? latest?.PublishedAtUtc;
            return new NotionCollectionView(c.Id, first?.Id, title ?? "Samling", c.HoldId,
                c.HoldName, manage, updated ?? c.CreatedAtUtc, c.IconEmojiId,
                manage ? latest?.LastEditedByName : latest?.PublishedEditorName, c.Slug, c.CoverId, c.WholePublishedBySub is not null);
        }).Where(p => p.CanManage || p.RootPageId is not null).OrderBy(p => p.Title).ToArray();
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateNotionCollection request, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        if (!await access.CanManageScopeAsync(request.HoldId, User, ct)) return NotFound();
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 200 || request.Title.Any(char.IsControl))
            return BadRequest(new { error = "invalid_title" });
        if (!await NotebookIcon.IsAvailableAsync(db, request.IconEmojiId, ct)) return BadRequest(new { error = "invalid_icon" });
        var slug = NotesRoutes.NormalizeSlug(request.Slug);
        if (slug is not null && !NotesRoutes.IsValidSlug(slug)) return InvalidSlug();
        if (await SlugInUse(slug, null, ct)) return SlugConflict();

        var id = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        var title = request.Title.Trim();
        var collection = new NotionCollection { Id = id, HoldId = request.HoldId, CreatedBySub = sub, CreatedAtUtc = now,
            Title = title, IconEmojiId = request.IconEmojiId, Slug = slug };
        var page = new NotionPage { Id = id, Collection = collection, HoldId = request.HoldId,
            Title = title, CreatedBySub = sub, CreatedAtUtc = now, UpdatedAtUtc = now, LastEditedByName = UserClaims.EditorName(User) };
        db.NotionCollections.Add(collection); db.NotionPages.Add(page);
        if (!await SaveSlugChanges(ct)) return SlugConflict();
        var holdName = request.HoldId is Guid hold ? await db.Hold.Where(h => h.Id == hold).Select(h => h.Name).SingleAsync(ct) : null;
        Response.Headers.CacheControl = "no-store";
        return Ok(new NotionCollectionView(id, id, page.Title, page.HoldId, holdName, true, now,
            collection.IconEmojiId, page.LastEditedByName, slug));
    }

    private Task<bool> SlugInUse(string? slug, Guid? exceptId, CancellationToken ct) =>
        slug is null ? Task.FromResult(false) : db.NotionCollections.AnyAsync(c => c.Slug == slug && c.Id != exceptId, ct);

    private async Task<bool> SaveSlugChanges(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_notion_collections_Slug" })
        {
            return false;
        }
    }

    private IActionResult InvalidSlug() => BadRequest(new { error = "invalid_collection_slug" });
    private IActionResult SlugConflict() => Conflict(new { error = "collection_slug_taken" });
}
