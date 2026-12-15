using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext
{
    public DbSet<CtfWorkshopChallenge> CtfWorkshopChallenges => Set<CtfWorkshopChallenge>();
    public DbSet<CtfVersion> CtfVersions => Set<CtfVersion>();
    public DbSet<CtfWorkshopAsset> CtfWorkshopAssets => Set<CtfWorkshopAsset>();

    private static void ConfigureCtfWorkshop(ModelBuilder model)
    {
        model.Entity<CtfWorkshopChallenge>(e =>
        {
            e.ToTable("ctf_challenges");
            e.HasKey(c => c.Id);
            e.Property(c => c.Revision).IsConcurrencyToken();
            e.HasIndex(c => new { c.AuthorSub, c.UpdatedAtUtc });
        });
        model.Entity<CtfVersion>(e =>
        {
            e.ToTable("ctf_versions");
            e.HasKey(v => v.Id);
            e.HasOne(v => v.Challenge).WithMany(c => c.Versions).HasForeignKey(v => v.ChallengeId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(v => new { v.ChallengeId, v.Number }).IsUnique();
            e.HasIndex(v => new { v.AuthorSub, v.NoticeRead, v.DecidedAtUtc });
            e.HasIndex(v => new { v.State, v.LabVersionId });
            e.HasIndex(v => v.Approved);
            e.Property(v => v.Title).HasMaxLength(150);
            e.Property(v => v.Category).HasMaxLength(64);
            e.Property(v => v.State).HasMaxLength(24);
        });
        model.Entity<CtfWorkshopAsset>(e =>
        {
            e.ToTable("ctf_workshop_assets");
            e.HasKey(a => a.Id);
            e.HasIndex(a => a.AuthorSub);
        });
    }
}
