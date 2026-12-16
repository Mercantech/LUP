using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Notebooks;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext
{
    public DbSet<GroupProject> GroupProjects => Set<GroupProject>();
    public DbSet<GroupProjectCourse> GroupProjectCourses => Set<GroupProjectCourse>();
    public DbSet<ProjectHoldSettings> ProjectHoldSettings => Set<ProjectHoldSettings>();
    public DbSet<ProjectHoldTeacher> ProjectHoldTeachers => Set<ProjectHoldTeacher>();
    public DbSet<ProjectHoldDraft> ProjectHoldDrafts => Set<ProjectHoldDraft>();
    public DbSet<ProjectImportLog> ProjectImportLogs => Set<ProjectImportLog>();

    private static void ConfigureGroupProjects(ModelBuilder model)
    {
        model.Entity<GroupProject>(e =>
        {
            e.ToTable("group_projects", t => t.HasCheckConstraint("CK_project_group", "\"Id\" = \"GroupId\""));
            e.HasKey(p => p.Id);
            e.Property(p => p.Id).ValueGeneratedNever();
            e.Property(p => p.Title).HasMaxLength(180);
            e.Property(p => p.Description).HasMaxLength(4000);
            e.Property(p => p.Version).IsConcurrencyToken();
            e.HasOne(p => p.Group).WithOne().HasForeignKey<GroupProject>(p => p.GroupId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(p => p.GroupId).IsUnique();
            e.HasOne(p => p.Hold).WithMany().HasForeignKey(p => p.HoldId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<GroupProjectCourse>(e =>
        {
            e.ToTable("group_project_courses");
            e.HasKey(x => new { x.ProjectId, x.CourseId });
            e.HasOne<GroupProject>().WithMany().HasForeignKey(x => x.ProjectId);
            e.HasOne<TeachingCourse>().WithMany().HasForeignKey(x => x.CourseId);
        });
        model.Entity<ProjectHoldSettings>(e =>
        {
            e.ToTable("project_hold_settings");
            e.HasKey(x => x.HoldId);
            e.HasOne<Hold>().WithOne().HasForeignKey<ProjectHoldSettings>(x => x.HoldId);
            e.HasIndex(x => new { x.TeacherSub, x.RequestId }).IsUnique();
            e.Property(x => x.SubjectName).HasMaxLength(120);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        model.Entity<ProjectHoldTeacher>(e =>
        {
            e.ToTable("project_hold_teachers");
            e.HasKey(x => new { x.HoldId, x.TeacherSub });
            e.HasOne<Hold>().WithMany().HasForeignKey(x => x.HoldId);
        });
        model.Entity<ProjectHoldDraft>(e =>
        {
            e.ToTable("project_hold_drafts");
            e.HasKey(x => x.TeacherSub);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        model.Entity<ProjectImportLog>(e =>
        {
            e.ToTable("project_import_log");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.HoldId);
        });
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StageGroupProjectsAsync(default).GetAwaiter().GetResult();
        using var tx = ProjectQuestDefaults.StageAsync(this, default).GetAwaiter().GetResult();
        var result = base.SaveChanges(acceptAllChangesOnSuccess);
        tx?.Commit();
        return result;
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        await StageGroupProjectsAsync(ct);
        await using var tx = await ProjectQuestDefaults.StageAsync(this, ct);
        var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
        if (tx != null) await tx.CommitAsync(ct);
        return result;
    }

    // Only touch aggregate roots whose roster or access changed. All writes, including the
    // notebook and the durable intent for the Git worker, commit in the same SaveChanges.
    private async Task StageGroupProjectsAsync(CancellationToken ct)
    {
        var entries = ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
        var ids = entries.Where(e => e.Entity is LearningGroup && e.State != EntityState.Deleted)
            .Select(e => ((LearningGroup)e.Entity).Id).ToHashSet();
        ids.UnionWith(entries.Where(e => e.Entity is GroupProject && e.State == EntityState.Modified &&
            e.Property(nameof(GroupProject.Archived)).IsModified).Select(e => ((GroupProject)e.Entity).GroupId));
        ids.UnionWith(entries.Select(e => e.Entity).OfType<LearningGroupMember>().Select(m => m.GroupId));
        var roster = entries.Where(e => e.State == EntityState.Modified).Select(e => e.Entity).OfType<Membership>().Select(m => m.Id).ToArray();
        var sets = entries.Where(e => e.State == EntityState.Modified).Select(e => e.Entity).OfType<LearningGroupSet>().Select(s => s.Id).ToArray();
        var holds = entries.Where(e => e.State == EntityState.Modified).Select(e => e.Entity).OfType<Hold>().Select(h => h.Id).ToArray();
        if (roster.Length + sets.Length + holds.Length > 0)
            ids.UnionWith(await LearningGroups.Where(g => holds.Contains(g.HoldId) ||
                g.GroupSetId.HasValue && sets.Contains(g.GroupSetId.Value) ||
                g.Members.Any(m => roster.Contains(m.MembershipId))).Select(g => g.Id).ToArrayAsync(ct));
        ids.ExceptWith(entries.Where(e => e.State == EntityState.Deleted).Select(e => e.Entity).OfType<LearningGroup>().Select(g => g.Id));
        if (ids.Count == 0) return;
        var added = entries.Where(e => e.State == EntityState.Added).Select(e => e.Entity).OfType<LearningGroup>().ToArray();
        if (added.Any(g => string.IsNullOrWhiteSpace(g.Name))) await NameNewGroupsAsync(added, ct);
        await StageProjectsAsync(ids, added.Select(g => g.Id).ToHashSet(), ct);
    }

    // Fingerprints describe the submitted request. Resolve omitted names only after checking
    // for a replay and before staging project titles, notebooks and repositories.
    private async Task NameNewGroupsAsync(LearningGroup[] added, CancellationToken ct)
    {
        var holds = added.Select(g => g.HoldId).Distinct().ToArray();
        var existing = await LearningGroups.Where(g => holds.Contains(g.HoldId))
            .Select(g => new { g.HoldId, g.Name }).ToListAsync(ct);
        var names = existing.ToLookup(g => g.HoldId, g => g.Name);
        foreach (var batch in added.GroupBy(g => g.HoldId))
        {
            var taken = names[batch.Key].ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var group in batch.Where(g => !string.IsNullOrWhiteSpace(g.Name))) taken.Add(group.Name.Trim());
            foreach (var group in batch.Where(g => string.IsNullOrWhiteSpace(g.Name)).OrderBy(g => g.BatchOrdinal))
            {
                var ordinal = group.BatchOrdinal ?? 0;
                do { group.Name = ProjectNames.Group(group.BatchRequestId ?? group.Id, ordinal++); }
                while (!taken.Add(group.Name));
            }
        }
    }

    public async Task StageProjectsAsync(HashSet<Guid> ids, HashSet<Guid> added, CancellationToken ct)
    {
        var existing = ids.Except(added).ToArray();
        if (existing.Length > 0)
        {
            await LearningGroups.Where(g => existing.Contains(g.Id)).Include(g => g.Members).ThenInclude(m => m.Membership).LoadAsync(ct);
            await GroupProjects.Where(p => existing.Contains(p.Id)).LoadAsync(ct);
        }
        var groups = LearningGroups.Local.Where(g => ids.Contains(g.Id)).ToArray();
        var holdIds = groups.Select(g => g.HoldId).Distinct().ToArray();
        var setIds = groups.Select(g => g.GroupSetId).OfType<Guid>().Distinct().ToArray();
        await Hold.Where(h => holdIds.Contains(h.Id)).LoadAsync(ct);
        await ProjectHoldSettings.Where(x => holdIds.Contains(x.HoldId)).LoadAsync(ct);
        if (setIds.Length > 0) await LearningGroupSets.Where(s => setIds.Contains(s.Id)).LoadAsync(ct);
        var memberships = LearningGroupMembers.Local.Where(m => ids.Contains(m.GroupId)).ToLookup(m => m.GroupId);
        var missing = memberships.SelectMany(x => x).Where(m => m.Membership is null).Select(m => m.MembershipId).ToArray();
        if (missing.Length > 0) await Memberships.Where(m => missing.Contains(m.Id)).LoadAsync(ct);
        var projects = GroupProjects.Local.ToDictionary(p => p.Id);
        if (groups.Any(g => !projects.ContainsKey(g.Id)))
            await TeachingCourses.Where(c => holdIds.Contains(c.HoldId) && !c.Archived).LoadAsync(ct);
        foreach (var group in groups)
        {
            var hold = Hold.Local.Single(h => h.Id == group.HoldId);
            var inactive = hold.Archived || group.GroupSetId is Guid setId &&
                !LearningGroupSets.Local.Any(s => s.Id == setId && s.HoldId == group.HoldId && !s.Archived);
            if (!projects.TryGetValue(group.Id, out var project))
            {
                var defaults = ProjectHoldSettings.Local.SingleOrDefault(x => x.HoldId == group.HoldId);
                var legacy = !added.Contains(group.Id);
                project = new GroupProject
                {
                    Id = group.Id, GroupId = group.Id, HoldId = group.HoldId,
                    Title = EditGroupProject.SuggestedTitle(defaults?.TitlePattern, group.Name),
                    StartsOn = defaults?.StartsOn, EndsOn = defaults?.EndsOn,
                    Imported = legacy, GitPaused = legacy, AutomaticGit = !legacy
                };
                GroupProjects.Add(project);
                var choices = TeachingCourses.Local.Where(c => c.HoldId == group.HoldId && !c.Archived).ToArray();
                var course = choices.FirstOrDefault(c => c.Id == defaults?.DefaultCourseId)
                    ?? (choices.Length == 1 && (defaults == null || defaults.Fingerprint == "") ? choices[0] : null);
                if (course != null) GroupProjectCourses.Add(new() { ProjectId = project.Id, CourseId = course.Id });
            }
            else if (!inactive && !project.Archived && Entry(project).State == EntityState.Unchanged &&
                Entry(group).Property(g => g.Name).IsModified)
            {
                // A rename in the class or roulette editor should only move a derived title.
                // A project edit can supply its own title and handles its own version increment.
                var original = Entry(group).Property(g => g.Name).OriginalValue;
                var pattern = ProjectHoldSettings.Local.SingleOrDefault(x => x.HoldId == group.HoldId)?.TitlePattern;
                if (project.Title == EditGroupProject.SuggestedTitle(pattern, original))
                {
                    var title = EditGroupProject.SuggestedTitle(pattern, group.Name);
                    if (title != project.Title)
                    {
                        project.Title = title;
                        project.Version++;
                    }
                }
            }
            if (group.HoldId != project.HoldId) throw new InvalidOperationException("Et projekt kan ikke flyttes mellem hold.");
            await ProjectNotebookProvisioning.SyncAsync(this, project,
                memberships[group.Id].Select(m => m.Membership).ToArray(), ct, inactive);
        }
    }
}
