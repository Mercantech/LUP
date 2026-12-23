using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext
{
    public DbSet<CityProfile> Cities => Set<CityProfile>();
    public DbSet<CityReceipt> CityReceipts => Set<CityReceipt>();
    public DbSet<CityFriendship> CityFriendships => Set<CityFriendship>();
    public DbSet<CityGift> CityGifts => Set<CityGift>();
    public DbSet<CityLot> CityLots => Set<CityLot>();

    private static void ConfigureCity(ModelBuilder model)
    {
        model.Entity<CityProfile>(entity =>
        {
            entity.ToTable("city_profiles");
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.HasIndex(row => row.UserSub).IsUnique();
        });
        model.Entity<CityReceipt>(entity =>
        {
            entity.ToTable("city_receipts");
            entity.HasKey(row => new { row.CityId, row.OperationId });
            entity.HasOne<CityProfile>().WithMany().HasForeignKey(row => row.CityId);
            entity.Property(row => row.Fingerprint).HasMaxLength(64);
        });
        model.Entity<CityFriendship>(entity =>
        {
            entity.ToTable("city_friendships", table =>
                table.HasCheckConstraint("ck_city_friendships_distinct", "\"SenderId\" <> \"RecipientId\""));
            entity.HasKey(row => new { row.SenderId, row.RecipientId });
            entity.HasOne<CityProfile>().WithMany().HasForeignKey(row => row.SenderId);
            entity.HasOne<CityProfile>().WithMany().HasForeignKey(row => row.RecipientId);
        });
        model.Entity<CityGift>(entity =>
        {
            entity.ToTable("city_gifts", table =>
                table.HasCheckConstraint("ck_city_gifts_valid", "\"Quantity\" > 0 AND \"SenderId\" <> \"RecipientId\""));
            entity.HasKey(row => new { row.SenderId, row.RecipientId, row.Day });
            entity.HasOne<CityProfile>().WithMany().HasForeignKey(row => row.SenderId);
            entity.HasOne<CityProfile>().WithMany().HasForeignKey(row => row.RecipientId);
        });
        model.Entity<CityLot>(entity =>
        {
            entity.ToTable("city_lots", table =>
            {
                table.HasCheckConstraint("ck_city_lots_positive", "\"Quantity\" > 0 AND \"Price\" > 0");
                table.HasCheckConstraint("ck_city_lots_buyer",
                    "\"BuyerId\" IS NULL OR (\"ClosedAtUtc\" IS NOT NULL AND \"SellerId\" <> \"BuyerId\")");
            });
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.HasOne<CityProfile>().WithMany().HasForeignKey(row => row.SellerId);
            entity.HasOne<CityProfile>().WithMany().HasForeignKey(row => row.BuyerId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(row => new { row.ClosedAtUtc, row.CreatedAtUtc });
        });
    }
}
