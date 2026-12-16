using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Mercantec.Tech.Api.Learning;

/// <summary>One persistent, versioned set per hold. Each group submits its own evidence.
/// Keeping the quest IDs when teachers change a rule preserves already awarded XP.</summary>
internal static class ProjectQuestDefaults
{
    internal static bool Valid(ProjectQuestOptions? options) =>
        options is { ReadmeWords: >= ProjectQuestOptions.MinReadmeWords and <= ProjectQuestOptions.MaxReadmeWords };

    internal static ProjectQuestSettings Read(IEnumerable<LearningQuest> quests, bool customVideo)
    {
        var rules = quests.ToDictionary(q => q.ProjectRequirement!);
        bool Enabled(string key) => rules.GetValueOrDefault(key)?.ProjectRuleEnabled ?? true;
        return new(new(Enabled("readme"), rules.GetValueOrDefault("readme")?.ProjectMinWords ?? 100,
            Enabled("image"), Enabled("video"), Enabled("description")),
            rules.Values.Select(q => q.ProjectRuleVersion ?? 0).DefaultIfEmpty().Max(), customVideo);
    }

    internal static void Apply(AppDbContext db, Guid holdId, ProjectQuestOptions options, int version,
        bool customVideo, IEnumerable<LearningQuest> current)
    {
        var rules = current.ToDictionary(q => q.ProjectRequirement!);
        Set("description", options.Description, "Præsentér jeres projekt",
            $"Skriv mindst {ProjectQuestOptions.DescriptionWords} ord i projektbeskrivelsen. Forklar idéen, og hvem den hjælper.",
            ProjectQuestOptions.DescriptionWords);
        Set("image", options.Image, "Giv projektet et billede",
            "Upload et projektbillede, der viser jeres løsning. Det bliver projektets forside.");
        Set("readme", options.Readme, "Dokumentér projektet i README",
            $"Skriv mindst {options.ReadmeWords} ord i README.md, og synkronisér med GitHub. Forklar formål, installation og brug. Kodeblokke, kommentarer og webadresser tæller ikke med.",
            options.ReadmeWords);
        Set("video", options.Video, "Vis jeres projekt i en video",
            "Upload en demovideo under Video og billede. Hele gruppen får godkendt questen, når videoen er behandlet.");

        void Set(string key, bool enabled, string title, string description, int? words = null)
        {
            if (!rules.TryGetValue(key, out var quest))
            {
                quest = QuestDefinition.Create(new(holdId, title, description, "group", true, null,
                    Kind: "side", Required: false));
                quest.ProjectRequirement = key;
                db.LearningQuests.Add(quest);
            }
            quest.Title = title;
            quest.Description = description;
            quest.ProjectMinWords = words;
            quest.ProjectRuleEnabled = enabled;
            quest.Published = enabled && !(key == "video" && customVideo);
            quest.ProjectRuleVersion = version;
        }
    }

    internal static IQueryable<LearningQuest> Rules(AppDbContext db, Guid holdId) =>
        db.LearningQuests.Where(q => q.HoldId == holdId && q.ProjectRequirement != null && q.LogbookProjectId == null);

    internal static Task<bool> CustomVideoAsync(AppDbContext db, Guid holdId, CancellationToken ct) =>
        db.LearningQuests.AnyAsync(q => q.HoldId == holdId && q.ProjectVideo && q.ProjectRequirement == null, ct);

    // Lock the parent even before the first quest exists. Group creation, repair and
    // teacher settings use the same lock, so concurrent first groups share the set.
    internal static Task<int> LockAsync(AppDbContext db, Guid holdId, CancellationToken ct) =>
        db.Hold.Where(h => h.Id == holdId).ExecuteUpdateAsync(s => s.SetProperty(h => h.Name, h => h.Name), ct);

    internal static async Task EnsureAsync(AppDbContext db, Guid holdId, CancellationToken ct)
    {
        if (await Rules(db, holdId).CountAsync(ct) == 4) return;
        await using var tx = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(ct) : null;
        if (await LockAsync(db, holdId, ct) == 0 || !await ProjectAccess.Active(db).AnyAsync(p => p.HoldId == holdId, ct)) return;
        var current = await Rules(db, holdId).ToArrayAsync(ct);
        if (current.Length < 4)
        {
            var settings = Read(current, await CustomVideoAsync(db, holdId, ct));
            Apply(db, holdId, settings.Options, settings.Version + 1, settings.CustomVideo, current);
            await db.SaveChangesAsync(ct);
        }
        if (tx != null) await tx.CommitAsync(ct);
    }

    // Called after StageGroupProjectsAsync and before the underlying save. Also react
    // to manual video rules changed through the quest editor or the hold settings.
    internal static async Task<IDbContextTransaction?> StageAsync(AppDbContext db, CancellationToken ct)
    {
        // Entries() triggers EF change detection. Inspect all four entity types in one pass,
        // including projects just staged by StageGroupProjectsAsync, on this shared save path.
        var projects = new HashSet<Guid>();
        var restored = new HashSet<Guid>();
        var staged = new HashSet<Guid>();
        var changed = new List<(LearningQuest Entity, EntityState State)>();
        foreach (var entry in db.ChangeTracker.Entries())
        {
            if (entry.State == EntityState.Unchanged) continue;
            switch (entry.Entity)
            {
                case GroupProject p when entry.State == EntityState.Added ||
                    entry.State == EntityState.Modified && !p.Archived && entry.Property(nameof(p.Archived)).IsModified:
                    projects.Add(p.HoldId);
                    break;
                case Hold h when entry.State == EntityState.Modified && !h.Archived && entry.Property(nameof(h.Archived)).IsModified:
                    restored.Add(h.Id);
                    break;
                case LearningGroupSet set when entry.State == EntityState.Modified && !set.Archived && entry.Property(nameof(set.Archived)).IsModified:
                    restored.Add(set.HoldId);
                    break;
                case LearningQuest { ProjectRequirement: not null, LogbookProjectId: null } rule when entry.State == EntityState.Added:
                    staged.Add(rule.HoldId);
                    break;
                case LearningQuest { ProjectRequirement: null } quest:
                    if (entry.State == EntityState.Modified ? entry.Property(nameof(quest.ProjectVideo)).IsModified : quest.ProjectVideo)
                        changed.Add((quest, entry.State));
                    break;
            }
        }
        // An older project may have been hidden during the startup upgrade. StageGroupProjects
        // has already loaded the projects belonging to any restored hold or group set.
        if (restored.Count > 0)
            projects.UnionWith(db.GroupProjects.Local.Where(p => !p.Archived && restored.Contains(p.HoldId))
                .Select(p => p.HoldId));
        if (projects.Count == 0 && changed.Count == 0) return null;
        var holds = projects.Union(changed.Select(e => e.Entity.HoldId)).Except(staged).Order().ToArray();
        if (holds.Length == 0) return null;

        var tx = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            foreach (var holdId in holds)
            {
                await LockAsync(db, holdId, ct);
                var rules = await Rules(db, holdId).ToArrayAsync(ct);
                if (rules.Length == 0 && !projects.Contains(holdId)) continue;
                var edits = changed.Where(e => e.Entity.HoldId == holdId).ToArray();
                if (edits.Length == 0 && rules.Length == 4) continue;
                var edited = edits.Select(e => e.Entity.Id).ToArray();
                var custom = edits.Any(e => e.State != EntityState.Deleted && e.Entity.ProjectVideo) ||
                    await db.LearningQuests.AnyAsync(q => q.HoldId == holdId && q.ProjectVideo &&
                        q.ProjectRequirement == null && !edited.Contains(q.Id), ct);
                var previous = Read(rules, custom);
                if (rules.Length == 4 && rules.Single(q => q.ProjectRequirement == "video").Published ==
                    (previous.Options.Video && !custom)) continue;
                Apply(db, holdId, previous.Options, previous.Version + 1, custom, rules);
            }
            return tx;
        }
        catch
        {
            if (tx != null) await tx.DisposeAsync();
            throw;
        }
    }
}
