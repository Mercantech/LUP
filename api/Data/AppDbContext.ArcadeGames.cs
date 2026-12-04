using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext
{
    public DbSet<ArcadeGameRun> ArcadeGameRuns => Set<ArcadeGameRun>();

    private static void ConfigureArcadeGames(ModelBuilder model)
    {
        model.Entity<ArcadeGameRun>(entity =>
        {
            entity.ToTable("arcade_game_runs");
            entity.HasKey(run => run.Id);
            entity.Property(run => run.Id).ValueGeneratedNever();
            entity.Property(run => run.Game).HasMaxLength(16).IsRequired();
            entity.Property(run => run.RulesVersion).HasMaxLength(32).IsRequired();
            entity.Property(run => run.ReplayHash).HasMaxLength(64);
            entity.HasIndex(run => new { run.UserSub, run.Game, run.CreatedAtUtc });
            entity.HasIndex(run => new { run.Game, run.RulesVersion, run.Score, run.DurationMs });
            entity.HasIndex(run => run.PublishedProfileSub);
            entity.HasOne<ProfileName>().WithMany().HasForeignKey(run => run.PublishedProfileSub)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
