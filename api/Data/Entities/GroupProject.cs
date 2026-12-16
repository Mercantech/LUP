namespace Mercantec.Tech.Api.Data.Entities;

// A stable shared key gives every saved group exactly one project, regardless of its name.
public sealed class GroupProject
{
    public Guid Id { get; set; }
    public Guid GroupId { get; set; }
    public LearningGroup Group { get; set; } = null!;
    public Guid HoldId { get; set; }
    public Hold Hold { get; set; } = null!;
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public DateOnly? StartsOn { get; set; }
    public DateOnly? EndsOn { get; set; }
    public bool Imported { get; set; }
    // Legacy projects are never silently enrolled in organization-wide provisioning.
    public bool AutomaticGit { get; set; }
    // An explicit choice made before a GitHub connection was available.
    public bool DeferredStandardRepository { get; set; }
    public bool GitPaused { get; set; }
    public bool Archived { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class GroupProjectCourse
{
    public Guid ProjectId { get; set; }
    public Guid CourseId { get; set; }
}

public sealed class ProjectHoldSettings
{
    public Guid HoldId { get; set; }
    public Guid RequestId { get; set; }
    public Guid TeacherSub { get; set; }
    public string Fingerprint { get; set; } = "";
    public string? SubjectName { get; set; }
    public string ClassName { get; set; } = "";
    public string TitlePattern { get; set; } = "{gruppe}";
    public DateOnly? StartsOn { get; set; }
    public DateOnly? EndsOn { get; set; }
    public Guid? DefaultCourseId { get; set; }
    public bool AllowEmpty { get; set; }
    public string Templates { get; set; } = "";
    public bool AutomationPaused { get; set; }
    public int Version { get; set; }
}

public sealed class ProjectHoldTeacher
{
    public Guid HoldId { get; set; }
    public Guid TeacherSub { get; set; }
}

public sealed class ProjectHoldDraft
{
    public Guid TeacherSub { get; set; }
    public string Content { get; set; } = "";
    public int Version { get; set; }
}

public sealed class ProjectImportLog
{
    public Guid Id { get; set; }
    public Guid TeacherSub { get; set; }
    public Guid HoldId { get; set; }
    public DateTimeOffset ImportedAtUtc { get; set; }
    public int Created { get; set; }
    public int Reused { get; set; }
}
