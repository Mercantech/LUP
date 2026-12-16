using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext
{
    public DbSet<DeploymentLink> DeploymentLinks => Set<DeploymentLink>();
    public DbSet<ProjectDeploymentAddress> ProjectDeploymentAddresses => Set<ProjectDeploymentAddress>();

    private static void ConfigureDeployments(ModelBuilder model)
    {
        model.Entity<DeploymentLink>(e =>
        {
            e.ToTable("project_deployment_links");
            e.HasKey(x => x.Id);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.Property(x => x.Repository).HasMaxLength(160);
            e.HasIndex(x => x.RepositoryId).IsUnique();
            e.HasIndex(x => x.Repository).IsUnique().HasFilter("\"RepositoryId\" IS NULL");
            e.HasOne<GroupProject>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.SetNull);
        });
        model.Entity<ProjectDeploymentAddress>(e =>
        {
            e.ToTable("project_deployment_addresses", t => t.HasCheckConstraint("ck_deployment_address_target",
                "(\"ProjectId\" IS NOT NULL AND \"Repository\" IS NULL AND \"RepositoryId\" IS NULL) OR (\"ProjectId\" IS NULL AND \"Repository\" IS NOT NULL)"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.Property(x => x.Url).HasMaxLength(1024);
            e.Property(x => x.Repository).HasMaxLength(160);
            e.HasIndex(x => new { x.ProjectId, x.Url }).IsUnique();
            e.HasIndex(x => new { x.RepositoryId, x.Url }).IsUnique();
            e.HasIndex(x => new { x.Repository, x.Url }).IsUnique().HasFilter("\"RepositoryId\" IS NULL");
            e.HasOne<GroupProject>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
