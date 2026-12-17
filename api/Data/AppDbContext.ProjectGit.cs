using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext
{
    public DbSet<ProjectGitPolicy> ProjectGitPolicies => Set<ProjectGitPolicy>();
    public DbSet<ProjectRepository> ProjectRepositories => Set<ProjectRepository>();
    public DbSet<ProjectGitIntervention> ProjectGitInterventions => Set<ProjectGitIntervention>();
    public DbSet<ProjectGitGrant> ProjectGitGrants => Set<ProjectGitGrant>();

    private static void ConfigureProjectGit(ModelBuilder model)
    {
        model.Entity<ProjectGitPolicy>(e =>
        {
            e.ToTable("project_git_policies");
            e.HasKey(x => x.HoldId);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasOne<Hold>().WithOne().HasForeignKey<ProjectGitPolicy>(x => x.HoldId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<ClassroomOrganizationBinding>().WithMany().HasForeignKey(x => x.BindingId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ProjectRepository>(e =>
        {
            e.ToTable("project_repositories");
            e.HasKey(x => x.ProjectId);
            e.Property(x => x.ProvisionName).HasMaxLength(100);
            e.HasIndex(x => x.RepositoryId).IsUnique();
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasOne<GroupProject>().WithOne().HasForeignKey<ProjectRepository>(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ClassroomOrganizationBinding>().WithMany().HasForeignKey(x => x.BindingId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ProjectGitIntervention>(e =>
        {
            e.ToTable("project_git_interventions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Action).HasMaxLength(16);
            e.Property(x => x.ContentHash).HasMaxLength(64);
            e.HasIndex(x => new { x.ProjectId, x.ContentHash });
            e.HasOne<ProjectRepository>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<ProjectGitGrant>(e =>
        {
            e.ToTable("project_git_grants");
            e.HasKey(x => new { x.ProjectId, x.UserSub });
            e.HasOne<ProjectRepository>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
