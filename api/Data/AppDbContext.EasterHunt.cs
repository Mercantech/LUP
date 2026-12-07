using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext
{
    public DbSet<EasterHuntPlayer> EasterHuntPlayers => Set<EasterHuntPlayer>();
    public DbSet<EasterHuntEncounter> EasterHuntEncounters => Set<EasterHuntEncounter>();

    private static void ConfigureEasterHunt(ModelBuilder model)
    {
        model.Entity<EasterHuntPlayer>(entity =>
        {
            entity.ToTable("easter_hunt_players");
            entity.HasKey(row => row.UserSub);
            entity.Property(row => row.UserSub).ValueGeneratedNever();
        });
        model.Entity<EasterHuntEncounter>(entity =>
        {
            entity.ToTable("easter_hunt_encounters", table => table.HasCheckConstraint("CK_easter_hunt_value",
                "(\"Rarity\" = 'common' AND \"Points\" = 1) OR (\"Rarity\" = 'rare' AND \"Points\" = 3) OR (\"Rarity\" = 'epic' AND \"Points\" = 8) OR (\"Rarity\" = 'golden' AND \"Points\" = 20)"));
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.Property(row => row.Month).HasMaxLength(7).IsRequired();
            entity.Property(row => row.Rarity).HasMaxLength(12).IsRequired();
            entity.HasIndex(row => new { row.UserSub, row.Month, row.ClaimedAtUnixSeconds });
            entity.HasIndex(row => new { row.Month, row.ClaimedAtUnixSeconds });
            entity.HasOne<EasterHuntPlayer>().WithMany().HasForeignKey(row => row.UserSub).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
