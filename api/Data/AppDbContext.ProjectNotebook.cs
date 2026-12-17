using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext
{
    public DbSet<ProjectLogFeedback> ProjectLogFeedback => Set<ProjectLogFeedback>();
    public DbSet<ProjectLogEntry> ProjectLogEntries => Set<ProjectLogEntry>();
    public DbSet<ProjectNotebookRevision> ProjectNotebookRevisions => Set<ProjectNotebookRevision>();

    private static void ConfigureProjectNotebook(ModelBuilder model)
    {
        model.Entity<Notebook>(e =>
        {
            // A project is never owned by an individual. Personal shares cannot grant project access.
            e.ToTable("notebooks", t => t.HasCheckConstraint("CK_notebooks_scope",
                "(\"OwnerSub\" IS NULL) <> (\"ProjectId\" IS NULL)"));
            e.HasOne<GroupProject>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.ProjectId).IsUnique();
            e.Property(x => x.ProjectAccessHash).HasMaxLength(64).IsConcurrencyToken();
        });
        model.Entity<NotebookDocument>(e =>
        {
            e.HasIndex(x => new { x.NotebookId, x.ProjectMembershipId }).IsUnique()
                .HasFilter("\"ProjectMembershipId\" IS NOT NULL");
            e.HasIndex(x => x.NotebookId, "UX_notebook_project_home").IsUnique()
                .HasFilter("\"Kind\" = 'project'");
        });
        model.Entity<ProjectLogEntry>(e =>
        {
            e.ToTable("project_log_entries");
            e.HasKey(x => new { x.PageId, x.Day });
            e.Property(x => x.Text).HasMaxLength(Mercantec.Tech.Contracts.SaveProjectLog.MaxLength);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => x.AuthorSub);
            e.HasOne<NotebookDocument>().WithMany().HasForeignKey(x => x.PageId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LearningQuest>().WithMany().HasForeignKey(x => x.QuestId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ProjectLogFeedback>(e =>
        {
            e.ToTable("project_log_feedback");
            e.HasKey(x => new { x.PageId, x.Day, x.TeacherSub, x.RequestId });
            e.Property(x => x.Text).HasMaxLength(Mercantec.Tech.Contracts.AddProjectLogFeedback.MaxLength);
            e.Property(x => x.TeacherName).HasMaxLength(200);
            e.HasOne<ProjectLogEntry>().WithMany().HasForeignKey(x => new { x.PageId, x.Day }).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<ProjectNotebookRevision>(e =>
        {
            e.ToTable("project_notebook_revisions");
            e.HasKey(x => new { x.PageId, x.Revision });
            e.HasOne<NotebookDocument>().WithMany().HasForeignKey(x => x.PageId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
