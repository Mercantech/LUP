using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Deployments;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/projects/deployments")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ProjectDeploymentsController(AppDbContext db, DeploymentCatalog catalog, IDokployReader reader)
    : ControllerBase
{
    private IActionResult? Denied(bool edit = false)
    {
        if (UserClaims.GetSub(User) is not Guid sub || sub == Guid.Empty) return Unauthorized();
        if (Request.Headers.TryGetValue(ProfileNameRules.SubjectHeader, out var expected) &&
            (!Guid.TryParse(expected.ToString(), out var account) || account != sub))
            return Conflict(new { error = "Kontoen er skiftet. Hent siden igen." });
        return edit && !UserClaims.IsTeacher(User) ? Forbid() : null;
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        if (Denied() is { } denied) return denied;
        return Ok(await catalog.ReadAsync(UserClaims.IsTeacher(User), ct));
    }

    [HttpGet("services/{key}/history")]
    public async Task<IActionResult> History(string key, CancellationToken ct)
    {
        if (Denied() is { } denied) return denied;
        try
        {
            var inventory = await reader.InventoryAsync(ct);
            var service = inventory.Services.FirstOrDefault(s => s.Key == key && DeploymentUrls.FullName(s.Repository) != null);
            if (service != null) return Ok(await reader.HistoryAsync(service, ct));
            if (inventory.Complete) return NotFound(new { error = "Tjenesten findes ikke." });
        }
        catch (HttpRequestException) { }
        return StatusCode(503, new { error = "Historikken kunne ikke hentes fra Dokploy. Prøv igen." });
    }

    [HttpPut("links")]
    public async Task<IActionResult> Link(SetDeploymentLink input, CancellationToken ct)
    {
        if (Denied(true) is { } denied) return denied;
        if (await catalog.FindAsync(input.Repository, ct) is not { } repo)
            return NotFound(new { error = "Repoet findes ikke længere i overblikket." });
        if (input.ProjectId is Guid project && !await db.GroupProjects.AnyAsync(p => p.Id == project, ct))
            return NotFound(new { error = "Projektet findes ikke længere." });

        var link = await db.DeploymentLinks
            .Where(x => (repo.Id.HasValue && x.RepositoryId == repo.Id) ||
                (x.RepositoryId == null || repo.Id == null) && x.Repository == repo.Slug)
            .OrderByDescending(l => l.RepositoryId.HasValue).FirstOrDefaultAsync(ct);
        if ((link?.Version ?? 0) != input.Version) return Changed();
        if (link == null)
        {
            if (input.ProjectId == null) return NoContent();
            link = new DeploymentLink { Id = Guid.NewGuid(), Version = 0 };
            db.DeploymentLinks.Add(link);
        }
        link.RepositoryId = repo.Id ?? link.RepositoryId;
        link.Repository = repo.Slug;
        link.ProjectId = input.ProjectId;
        link.Version++;
        return await SaveAsync(ct);
    }

    [HttpPost("addresses")]
    public Task<IActionResult> AddAddress(SaveDeploymentAddress input, CancellationToken ct) =>
        WriteAddressAsync(null, input, ct);

    [HttpPut("addresses/{id:guid}")]
    public Task<IActionResult> EditAddress(Guid id, SaveDeploymentAddress input, CancellationToken ct) =>
        WriteAddressAsync(id, input, ct);

    private async Task<IActionResult> WriteAddressAsync(Guid? id, SaveDeploymentAddress input, CancellationToken ct)
    {
        if (Denied(true) is { } denied) return denied;
        if (DeploymentUrls.Normalize(input.Url) is not { } url)
            return BadRequest(new { error = "Brug en offentlig HTTPS-adresse uden login, parametre eller fragment." });
        if (input.ProjectId.HasValue == !string.IsNullOrWhiteSpace(input.Repository))
            return BadRequest(new { error = "Vælg enten et projekt eller et repo." });

        DeploymentCatalog.Repo? repo = null;
        if (input.ProjectId is Guid project)
        {
            if (!await db.GroupProjects.AnyAsync(p => p.Id == project, ct))
                return NotFound(new { error = "Projektet findes ikke længere." });
        }
        else if ((repo = await catalog.FindAsync(input.Repository!, ct)) == null)
            return NotFound(new { error = "Repoet findes ikke længere." });

        ProjectDeploymentAddress address;
        if (id == null)
        {
            address = new ProjectDeploymentAddress { Id = Guid.NewGuid(), Version = 0 };
            db.ProjectDeploymentAddresses.Add(address);
        }
        else
        {
            if (await db.ProjectDeploymentAddresses.FindAsync([id.Value], ct) is not { } current ||
                current.Version != input.Version || current.ProjectId != input.ProjectId ||
                repo != null && !repo.Matches(current.RepositoryId, current.Repository)) return Changed();
            address = current;
        }
        address.ProjectId = input.ProjectId;
        address.RepositoryId = repo?.Id ?? address.RepositoryId;
        address.Repository = repo?.Slug;
        address.Url = url;
        address.Version++;
        return await SaveAsync(ct);
    }

    [HttpDelete("addresses/{id:guid}")]
    public async Task<IActionResult> RemoveAddress(Guid id, [FromQuery] int version, CancellationToken ct)
    {
        if (Denied(true) is { } denied) return denied;
        if (await db.ProjectDeploymentAddresses.FindAsync([id], ct) is not { } address || address.Version != version)
            return Changed();
        db.ProjectDeploymentAddresses.Remove(address);
        return await SaveAsync(ct);
    }

    private ConflictObjectResult Changed() => Conflict(new { error = "Oplysningerne er ændret. Hent siden igen." });

    private async Task<IActionResult> SaveAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Changed(); }
        catch (DbUpdateException e) when (e.InnerException is Npgsql.PostgresException { SqlState: "23505" or "23503" })
        { return Conflict(new { error = "Adressen eller koblingen findes allerede, eller projektet er ændret." }); }
        return NoContent();
    }
}
