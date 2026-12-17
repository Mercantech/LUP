using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext
{
    public DbSet<ProjectMediaVersion> ProjectMedia => Set<ProjectMediaVersion>();
    public DbSet<ProjectMediaReceipt> ProjectMediaReceipts => Set<ProjectMediaReceipt>();

    private static void ConfigureProjectMedia(ModelBuilder model)
    {
        model.Entity<ProjectMediaReceipt>(e =>
        {
            e.ToTable("project_media_receipts");
            e.HasKey(x => new { x.ProjectId, x.UploadId });
            e.HasIndex(x => x.FileAssetId).IsUnique();
            e.HasIndex(x => x.State);
            e.Property(x => x.State).HasMaxLength(32);
            e.Property(x => x.Title).HasMaxLength(160);
            e.Property(x => x.Kind).HasMaxLength(8);
            e.Property(x => x.TeacherName).HasMaxLength(200);
            e.Property(x => x.Hash).HasMaxLength(64);
            e.HasOne<GroupProject>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ProjectMediaVersion>(e =>
        {
            e.ToTable("project_media_versions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Kind).HasMaxLength(8);
            e.Property(x => x.Title).HasMaxLength(160);
            e.HasIndex(x => new { x.ProjectId, x.Kind, x.Version }).IsUnique();
            e.HasIndex(x => new { x.ProjectId, x.UploadId }).IsUnique();
            e.HasIndex(x => x.FileAssetId).IsUnique();
            e.HasIndex(x => x.RevisionId).IsUnique();
            e.HasOne<ProjectMediaReceipt>().WithMany().HasForeignKey(x => new { x.ProjectId, x.UploadId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LearningQuest>().WithMany().HasForeignKey(x => x.QuestId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<SubmissionRevision>().WithMany().HasForeignKey(x => x.RevisionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.FileAsset).WithMany().HasForeignKey(x => x.FileAssetId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
