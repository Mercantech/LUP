using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext
{
    public DbSet<ClassroomRoster> ClassroomRosters => Set<ClassroomRoster>();

    private static void ConfigureClassroomRosters(ModelBuilder model)
    {
        model.Entity<ClassroomRoster>(entity =>
        {
            entity.ToTable("classroom_rosters");
            entity.HasKey(r => r.Id);
            entity.HasOne<Hold>().WithMany().HasForeignKey(r => r.HoldId).OnDelete(DeleteBehavior.Cascade);
            entity.Property(r => r.Name).HasMaxLength(120);
            entity.Property(r => r.MembersJson).HasColumnType("jsonb");
            entity.Property(r => r.Version).IsConcurrencyToken();
        });
    }
}
