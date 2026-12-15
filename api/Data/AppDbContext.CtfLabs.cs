using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext
{
    public DbSet<CtfLabPolicy> CtfLabPolicies => Set<CtfLabPolicy>();
    public DbSet<CtfLabVersion> CtfLabVersions => Set<CtfLabVersion>();
    public DbSet<CtfLabSession> CtfLabSessions => Set<CtfLabSession>();

    private static void ConfigureCtfLabs(ModelBuilder model)
    {
        model.Entity<CtfLabPolicy>(e =>
        {
            e.ToTable("ctf_lab_settings");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasData(new CtfLabPolicy());
        });
        model.Entity<CtfLabVersion>(e =>
        {
            e.ToTable("ctf_lab_versions");
            e.HasIndex(x => new { x.State, x.SubmittedUtc });
            e.HasIndex(x => x.OwnerSub);
            e.Property(x => x.State).HasMaxLength(16).IsConcurrencyToken();
            e.Property(x => x.Title).HasMaxLength(120);
            e.Property(x => x.GitHubCommit).HasMaxLength(240);
            e.Property(x => x.ArchiveSha256).HasMaxLength(64);
            e.Property(x => x.ImageDigest).HasMaxLength(71);
        });
        model.Entity<CtfLabSession>(e =>
        {
            e.ToTable("ctf_lab_sessions");
            e.HasIndex(x => new { x.Kind, x.ActivityId, x.OwnerId }).IsUnique();
            e.HasIndex(x => x.SessionId).IsUnique();
            e.HasIndex(x => new { x.State, x.RequestedUtc });
            e.HasIndex(x => x.OwnerId);
            e.Property(x => x.State).HasMaxLength(16);
            e.Property(x => x.Kind).HasMaxLength(16);
            e.Property(x => x.Revision).IsConcurrencyToken();
            e.HasOne<CtfLabVersion>().WithMany().HasForeignKey(x => x.LabVersionId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
