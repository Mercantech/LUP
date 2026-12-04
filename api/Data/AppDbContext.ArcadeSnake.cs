using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext
{
    public DbSet<ArcadeSnakeRun> ArcadeSnakeRuns => Set<ArcadeSnakeRun>();

    private static void ConfigureArcadeSnake(ModelBuilder model)
    {
        model.Entity<ArcadeSnakeRun>(entity =>
        {
            entity.ToTable("arcade_snake_runs");
            entity.HasKey(run => run.Id);
            entity.Property(run => run.Id).ValueGeneratedNever();
            entity.Property(run => run.RulesVersion).HasMaxLength(32).IsRequired();
            entity.Property(run => run.ReplayHash).HasMaxLength(64);
            entity.HasIndex(run => new { run.UserSub, run.CreatedAtUtc });
            entity.HasIndex(run => new { run.RulesVersion, run.Score, run.Won, run.DurationMs });
            entity.HasIndex(run => run.PublishedProfileSub);
            entity.HasOne<ProfileName>().WithMany().HasForeignKey(run => run.PublishedProfileSub)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
