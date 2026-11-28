using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext
{
    public DbSet<ClassroomOrganizationBinding> ClassroomBindings => Set<ClassroomOrganizationBinding>();
    public DbSet<ClassroomAssignment> ClassroomAssignments => Set<ClassroomAssignment>();
    public DbSet<ClassroomWorkspace> ClassroomWorkspaces => Set<ClassroomWorkspace>();
    public DbSet<ClassroomEnrollment> ClassroomEnrollments => Set<ClassroomEnrollment>();

    private static void ConfigureGitHubClassroom(ModelBuilder model)
    {
        model.Entity<ClassroomOrganizationBinding>(e =>
        {
            e.ToTable("classroom_organizations");
            e.HasIndex(x => new { x.HoldId, x.TeacherSub, x.OrganizationId }).IsUnique();
            e.HasOne<Hold>().WithMany().HasForeignKey(x => x.HoldId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<ClassroomAssignment>(e =>
        {
            e.ToTable("classroom_assignments");
            e.HasKey(x => x.QuestId);
            e.HasOne(x => x.Quest).WithOne().HasForeignKey<ClassroomAssignment>(x => x.QuestId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Binding).WithMany().HasForeignKey(x => x.BindingId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ClassroomRoster>().WithMany().HasForeignKey(x => x.RosterId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LearningGroupSet>().WithMany().HasForeignKey(x => x.StudentGroupSetId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasIndex(x => x.InviteToken).IsUnique();
        });
        model.Entity<ClassroomWorkspace>(e =>
        {
            e.ToTable("classroom_workspaces");
            e.HasIndex(x => new { x.QuestId, x.OwnerKey }).IsUnique();
            e.HasOne<ClassroomAssignment>().WithMany().HasForeignKey(x => x.QuestId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Group).WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<QuestSubmission>().WithMany().HasForeignKey(x => x.SubmissionId).OnDelete(DeleteBehavior.SetNull);
        });
        model.Entity<ClassroomEnrollment>(e =>
        {
            e.ToTable("classroom_enrollments");
            e.HasIndex(x => new { x.QuestId, x.UserSub }).IsUnique();
            e.HasOne(x => x.Workspace).WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
