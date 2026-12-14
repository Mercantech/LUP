using System.Security.Cryptography;
using System.Text;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Notebooks;

/// <summary>Stage notebook and membership changes in the same unit of work as the group.</summary>
public static class ProjectNotebookProvisioning
{
    public static async Task SyncAsync(AppDbContext db, GroupProject project,
        IReadOnlyCollection<Membership> members, CancellationToken ct, bool archived = false)
    {
        if (members.Any(m => m.HoldId != project.HoldId || m.Id == Guid.Empty))
            throw new InvalidOperationException("Et gruppemedlem tilhører ikke projektets hold.");

        var now = DateTimeOffset.UtcNow;
        var added = db.Entry(project).State == EntityState.Added;
        var book = db.Notebooks.Local.SingleOrDefault(n => n.ProjectId == project.Id);
        if (book is null && !added)
            book = await db.Notebooks.SingleOrDefaultAsync(n => n.ProjectId == project.Id, ct);
        if (book is null)
        {
            book = new Notebook { Id = Guid.NewGuid(), ProjectId = project.Id, CreatedAtUtc = now };
            db.Notebooks.Add(book);
        }

        // Do not fetch Yjs bodies when a group changes, or query the DB for newly created groups.
        var pages = db.NotebookDocuments.Local.Where(p => p.NotebookId == book.Id).ToDictionary(p => p.Id);
        if (db.Entry(book).State != EntityState.Added)
        {
            var existing = await db.NotebookDocuments.AsNoTracking().Where(p => p.NotebookId == book.Id)
                .Select(p => new NotebookDocument
                {
                    Id = p.Id, NotebookId = p.NotebookId, Kind = p.Kind, ParentPageId = p.ParentPageId,
                    Title = p.Title, ProjectMembershipId = p.ProjectMembershipId,
                    ProjectMemberLeft = p.ProjectMemberLeft, LifecycleVersion = p.LifecycleVersion
                }).ToListAsync(ct);
            foreach (var page in existing)
                if (pages.TryAdd(page.Id, page)) db.NotebookDocuments.Attach(page);
        }

        var roster = members.DistinctBy(m => m.Id).OrderBy(m => m.Id).ToArray();
        // Name changes leave live sessions intact. A move, claim or archive rotates the room
        // for every page and drawing. The storage endpoint rejects saves from old rooms.
        var accessKey = $"{project.Archived || archived}|" + string.Join("|", roster.Select(m => $"{m.Id:D}:{m.UserSub:D}"));
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(accessKey)));
        if (hash != book.ProjectAccessHash)
        {
            book.ProjectAccessHash = hash;
            foreach (var page in pages.Values) page.LifecycleVersion++;
        }

        var home = pages.Values.SingleOrDefault(p => p.Kind == "project") ?? Create("project", "Fælles forside");
        var byMember = pages.Values.Where(p => p.ProjectMembershipId != null).ToDictionary(p => p.ProjectMembershipId!.Value);
        var names = roster.ToDictionary(m => m.Id, m => DisplayName(m.DisplayName));
        // A roster import can assign several IDs with identical prefixes. Number identical
        // display names in stable membership order and keep the full ID as the only page key.
        foreach (var group in names.GroupBy(pair => pair.Value, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1 || g.Key == "Gruppemedlem").ToArray())
        {
            var number = 0;
            foreach (var member in group) names[member.Key] = $"{member.Value} ({++number})";
        }
        foreach (var m in roster)
        {
            var name = names[m.Id];
            if (!byMember.Remove(m.Id, out var page)) page = Create("project-member", name, home.Id, m.Id);
            page.Title = name;
            page.ParentPageId = home.Id;
            page.ProjectMemberLeft = false;
        }
        foreach (var former in byMember.Values)
        {
            former.ParentPageId = home.Id;
            former.ProjectMemberLeft = true;
        }

        NotebookDocument Create(string kind, string title, Guid? parent = null, Guid? membership = null)
        {
            var page = new NotebookDocument
            {
                Id = Guid.NewGuid(), NotebookId = book.Id, Kind = kind, Title = title,
                ParentPageId = parent, ProjectMembershipId = membership, CreatedAtUtc = now, UpdatedAtUtc = now
            };
            db.NotebookDocuments.Add(page);
            return page;
        }
    }

    private static string DisplayName(string? name)
    {
        var cleaned = string.Concat((name ?? "").Where(c => !char.IsControl(c))).Trim();
        if (cleaned.Length == 0) return "Gruppemedlem";
        return cleaned.Length <= 180 ? cleaned : cleaned[..(char.IsHighSurrogate(cleaned[179]) ? 179 : 180)];
    }
}
