using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Deployments;

// This projection is for logged-in users only. It never grants project or Classroom access.
public sealed class DeploymentCatalog(AppDbContext db, IDokployReader reader, IDeploymentGitHub github,
    DeploymentMonitoring monitoring)
{
    internal sealed record Repo(string Name, long? Id, Guid? AutomaticProject)
    {
        public readonly List<DokployService> Services = [];
        public string Slug => Name.ToLowerInvariant();
        public bool Matches(long? id, string? name) => id.HasValue && Id.HasValue
            ? id == Id : string.Equals(name, Name, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record ProjectInfo(Guid Id, string Title, string Group, string Hold, bool Archived);

    private async Task<Dictionary<string, Repo>> RepositoriesAsync(DokployInventory inventory, CancellationToken ct)
    {
        var known = await (from r in db.ProjectRepositories.AsNoTracking()
            join o in ProjectGitService.Destinations(db) on r.BindingId equals o.Id
            join p in db.GroupProjects on r.ProjectId equals p.Id
            where o.HoldId == p.HoldId && r.RepositoryId > 0 && r.FullName != null
            select new { r.ProjectId, r.RepositoryId, r.FullName }).ToArrayAsync(ct);
        var byId = new Dictionary<long, Repo>();
        var byName = new Dictionary<string, Repo>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in known)
        {
            if (DeploymentUrls.FullName(item.FullName) is not { } name) continue;
            var repo = new Repo(name, item.RepositoryId, item.ProjectId);
            byId[item.RepositoryId!.Value] = repo;
            byName[name] = repo;
        }

        // Resolve only the repositories Dokploy actually references. A name can be reused
        // after a rename, so prefer a verified GitHub ID to a stale FullName in the database.
        var groups = inventory.Services.Where(s => DeploymentUrls.FullName(s.Repository) != null)
            .GroupBy(s => s.Repository, StringComparer.OrdinalIgnoreCase).ToArray();
        var resolved = await Task.WhenAll(groups.Select(g => github.LookupAsync(g.Key, ct)));
        for (var i = 0; i < groups.Length; i++)
        {
            var name = groups[i].Key;
            Repo repo;
            if (resolved[i] is { } remote)
            {
                if (!byId.TryGetValue(remote.Id, out var saved))
                    repo = new(remote.FullName, remote.Id, null);
                else if (saved.Name != remote.FullName)
                {
                    if (byName.GetValueOrDefault(saved.Name) == saved) byName.Remove(saved.Name);
                    repo = saved with { Name = remote.FullName };
                }
                else repo = saved;
                byId[remote.Id] = repo;
            }
            else repo = byName.GetValueOrDefault(name) ?? new(name, null, null);
            repo.Services.AddRange(groups[i]);
            byName[repo.Name] = repo;
        }
        // Keep teacher-maintained addresses editable even after a service disappears.
        var manual = await db.ProjectDeploymentAddresses.AsNoTracking().Where(a => a.Repository != null)
            .Select(a => new { a.Repository, a.RepositoryId }).Distinct().ToListAsync(ct);
        foreach (var item in manual)
        {
            if (DeploymentUrls.FullName(item.Repository) is not { } name ||
                item.RepositoryId is long id && byId.ContainsKey(id)) continue;
            byName.TryAdd(name, new(name, item.RepositoryId, null));
        }
        return byName;
    }

    internal async Task<Repo?> FindAsync(string name, CancellationToken ct)
    {
        if (DeploymentUrls.FullName(name) == null) return null;
        return (await RepositoriesAsync(await reader.InventoryAsync(ct), ct)).GetValueOrDefault(name);
    }

    public async Task<DeploymentOverview> ReadAsync(bool canManage, CancellationToken ct)
    {
        var inventory = await reader.InventoryAsync(ct);
        var projects = await db.GroupProjects.AsNoTracking().Where(p => p.HoldId == p.Group.HoldId)
            .Select(p => new ProjectInfo(p.Id, p.Title, p.Group.Name, p.Hold.Name, p.Archived || p.Hold.Archived ||
                db.LearningGroupSets.Any(s => s.Id == p.Group.GroupSetId && s.Archived))).ToArrayAsync(ct);
        var repos = await RepositoriesAsync(inventory, ct);
        var links = await db.DeploymentLinks.AsNoTracking().ToListAsync(ct);
        var addresses = await db.ProjectDeploymentAddresses.AsNoTracking().OrderBy(a => a.Url).ToListAsync(ct);
        var snapshot = monitoring.Snapshot;
        DeploymentAddress Manual(ProjectDeploymentAddress a) => snapshot.For(a.Url, a.Id, a.Version);
        DeploymentService Service(DokployService s) => new(s.Key, s.Name, s.Branch, s.Environment, s.Latest,
            s.Urls.Select(DeploymentUrls.Normalize).OfType<string>().Distinct().Select(url => snapshot.For(url)).ToArray(),
            s.Recent, s.LastSuccess);
        var attached = projects.ToDictionary(p => p.Id, _ => new List<DeploymentRepository>());
        var unassigned = new List<DeploymentProject>();
        foreach (var repo in repos.Values.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase))
        {
            var link = links.Where(l => repo.Matches(l.RepositoryId, l.Repository))
                .OrderByDescending(l => l.RepositoryId.HasValue).FirstOrDefault();
            var target = link?.ProjectId ?? repo.AutomaticProject;
            var dto = new DeploymentRepository(repo.Name, $"https://github.com/{repo.Name}", link?.ProjectId != null,
                link?.Version ?? 0, repo.Services.Select(Service).ToArray(),
                addresses.Where(a => repo.Matches(a.RepositoryId, a.Repository)).Select(Manual).ToArray());
            if (target is Guid id && attached.TryGetValue(id, out var list)) list.Add(dto);
            else unassigned.Add(new(null, repo.Name.Split('/')[1], null, null, false, [dto], []));
        }
        var perProject = addresses.Where(a => a.ProjectId != null).ToLookup(a => a.ProjectId!.Value);
        var rows = projects.OrderBy(p => p.Archived).ThenBy(p => p.Hold).ThenBy(p => p.Title)
            .Select(p => new DeploymentProject(p.Id, p.Title, p.Group, p.Hold, p.Archived, attached[p.Id].ToArray(),
                perProject[p.Id].Select(Manual).ToArray())).Concat(unassigned).ToArray();
        return new(rows, canManage, inventory.Complete, inventory.FetchedAt, snapshot.Available);
    }
}
