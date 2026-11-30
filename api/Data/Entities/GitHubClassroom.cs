namespace Mercantec.Tech.Api.Data.Entities;

public sealed class ClassroomOrganizationBinding
{
    public Guid Id { get; set; }
    public Guid HoldId { get; set; }
    public Guid TeacherSub { get; set; }
    public long TeacherGitHubId { get; set; }
    public long OrganizationId { get; set; }
    public string Login { get; set; } = "";
    public string? DisplayName { get; set; }
    public string ProtectedToken { get; set; } = "";
}

public sealed class ClassroomAssignment
{
    public Guid QuestId { get; set; }
    public LearningQuest Quest { get; set; } = null!;
    public Guid BindingId { get; set; }
    public ClassroomOrganizationBinding Binding { get; set; } = null!;
    public string? Template { get; set; }
    public bool IsPrivate { get; set; }
    public string InviteToken { get; set; } = "";
    public string Slug { get; set; } = "";
    public Guid? RosterId { get; set; }
    public bool EnforceRoster { get; set; }
    public int? MaxTeamSize { get; set; }
    public bool AllowStudentGroups { get; set; }
    public Guid? StudentGroupSetId { get; set; }
    public bool Archived { get; set; }
}

public sealed class ClassroomWorkspace
{
    public Guid Id { get; set; }
    public Guid QuestId { get; set; }
    public string OwnerKey { get; set; } = "";
    public Guid? GroupId { get; set; }
    public LearningGroup? Group { get; set; }
    public Guid CreatedBySub { get; set; }
    public bool StudentCreated { get; set; }
    public string RepositoryName { get; set; } = "";
    public string? Template { get; set; }
    public bool IsPrivate { get; set; }
    public long? RepositoryId { get; set; }
    public long? TeamId { get; set; }
    public string? FullName { get; set; }
    public string? Url { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public Guid? SubmissionId { get; set; }
}

public sealed class ClassroomEnrollment
{
    public Guid Id { get; set; }
    public Guid QuestId { get; set; }
    public Guid UserSub { get; set; }
    public long GitHubId { get; set; }
    public Guid WorkspaceId { get; set; }
    public ClassroomWorkspace Workspace { get; set; } = null!;
    public string Status { get; set; } = "pending";
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset? AcceptedAtUtc { get; set; }
    public string? Error { get; set; }
}
