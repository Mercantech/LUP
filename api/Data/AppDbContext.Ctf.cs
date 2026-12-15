using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext
{
    public DbSet<CtfProfile> CtfProfiles => Set<CtfProfile>();
    public DbSet<CtfExclusion> CtfExclusions => Set<CtfExclusion>();
    public DbSet<CtfProgress> CtfProgress => Set<CtfProgress>();

    private static void ConfigureCtf(ModelBuilder model)
    {
        ConfigureCtfWorkshop(model);
        ConfigureCtfEvents(model);
        ConfigureCtfLabs(model);
        model.Entity<CtfProfile>(e =>
        {
            e.ToTable("ctf_profiles");
            e.HasKey(x => x.UserSub);
            e.Property(x => x.UserSub).ValueGeneratedNever();
            e.Property(x => x.Alias).HasMaxLength(24);
            e.Property(x => x.AliasKey).HasMaxLength(48);
            e.HasIndex(x => x.AliasKey).IsUnique();
        });
        model.Entity<CtfExclusion>(e =>
        {
            e.ToTable("ctf_exclusions");
            e.HasIndex(x => new { x.ChallengeId, x.UserSub });
        });
        model.Entity<CtfProgress>(e =>
        {
            e.ToTable("ctf_progress");
            e.HasKey(x => new { x.ActivityId, x.OwnerId });
            e.HasOne<CtfActivity>().WithMany().HasForeignKey(x => x.ActivityId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.OwnerId, x.ChallengeId }).IsUnique().HasFilter("\"Personal\" = TRUE");
            e.HasIndex(x => new { x.Personal, x.CompletedAtUtc });
        });
    }
}
