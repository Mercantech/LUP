using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext
{
    public DbSet<CtfEvent> CtfEvents => Set<CtfEvent>();
    public DbSet<CtfTeam> CtfTeams => Set<CtfTeam>();
    public DbSet<CtfEventMember> CtfEventMembers => Set<CtfEventMember>();
    public DbSet<CtfActivity> CtfActivities => Set<CtfActivity>();

    // At and after start, a team that has reached the minimum keeps access after a transfer.
    // Reconstruct the roster immediately before each departure, including members who left later.
    public IQueryable<Guid> CtfReadyTeamIds() =>
        from team in CtfTeams
        join game in CtfEvents on team.EventId equals game.Id
        where CtfEventMembers.Count(m => m.TeamId == team.Id && m.LeftAtUtc == null) >= game.MinTeamSize ||
            CtfEventMembers.Any(left => left.TeamId == team.Id && left.LeftAtUtc > game.StartsAtUtc &&
                CtfEventMembers.Count(m => m.TeamId == team.Id && m.JoinedAtUtc < left.LeftAtUtc &&
                    (m.LeftAtUtc == null || m.LeftAtUtc >= left.LeftAtUtc)) >= game.MinTeamSize)
        select team.Id;

    private static void ConfigureCtfEvents(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CtfEvent>(e =>
        {
            e.ToTable("ctf_events");
            e.Property(x => x.Title).HasMaxLength(140);
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.Formation).HasMaxLength(16);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => x.StartsAtUtc);
        });
        modelBuilder.Entity<CtfTeam>(e =>
        {
            e.ToTable("ctf_teams");
            e.Property(x => x.Name).HasMaxLength(64);
            e.Property(x => x.NameKey).HasMaxLength(128);
            e.HasIndex(x => new { x.EventId, x.NameKey }).IsUnique();
            e.HasOne<CtfEvent>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CtfEventMember>(e =>
        {
            e.ToTable("ctf_event_members");
            e.HasIndex(x => new { x.EventId, x.UserSub }).IsUnique().HasFilter("\"LeftAtUtc\" IS NULL");
            e.HasIndex(x => new { x.TeamId, x.UserSub });
            e.HasIndex(x => new { x.UserSub, x.LeftAtUtc });
            e.HasOne<CtfEvent>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<CtfTeam>().WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<CtfActivity>(e =>
        {
            e.ToTable("ctf_activities");
            e.HasIndex(x => new { x.EventId, x.ChallengeId }).IsUnique();
            e.HasIndex(x => x.ChallengeId).IsUnique().HasFilter("\"EventId\" IS NULL");
            e.HasOne<CtfEvent>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<CtfVersion>().WithMany().HasForeignKey(x => x.VersionId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
