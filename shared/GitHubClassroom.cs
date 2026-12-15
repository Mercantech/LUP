namespace Mercantec.Tech.Contracts;

public sealed record BindClassroomOrganization(string Organization, long GitHubId, string Token)
{
    public override string ToString() => Organization;
}
public sealed record GitHubClassroomOrganization(Guid Id, string Login, string? DisplayName = null, long GitHubOrganizationId = 0);
public sealed record RenameClassroomOrganization(string? DisplayName);
public sealed record SaveGitHubClassroomAssignment(Guid OrganizationId, string? TemplateFullName, bool IsPrivate = true,
    Guid? RosterId = null, bool EnforceRoster = true, string? Slug = null, int? MaxTeamSize = null,
    bool AllowStudentGroups = false, bool Archived = false);
public sealed record AcceptGitHubClassroomAssignment(long GitHubId, Guid? GroupId = null);
public sealed record CreateGitHubClassroomGroup(string Name, long GitHubId);
public sealed record GitHubClassroomGroupMember(string DisplayName, string? GitHubLogin, long? GitHubId);
public sealed record GitHubClassroomGroup(Guid Id, string Name, int MemberCount, GitHubClassroomGroupMember[] Members);
public sealed record GitHubClassroomRepositoryLink(string Url);
public sealed record GitHubClassroomAssignment(Guid QuestId, Guid HoldId, string Title, string SubmissionMode,
    bool CanManage, Guid OrganizationId, string Organization, string? TemplateFullName, bool IsPrivate, string? InviteToken,
    GitHubClassroomEnrollment? Enrollment, Guid? RosterId, bool EnforceRoster, string Slug, int? MaxTeamSize,
    bool AllowStudentGroups, bool Archived);
public sealed record GitHubClassroomEnrollment(Guid Id, long GitHubId, Guid? GroupId, string Status, string? Error,
    string? RepositoryFullName, string? RepositoryUrl, Guid? SubmissionId, DateTimeOffset? StartedAtUtc = null, DateTimeOffset? AcceptedAtUtc = null,
    string? GitHubLogin = null);
public sealed record GitHubClassroomDashboard(Guid QuestId, GitHubClassroomStudent[] Students, GitHubClassroomRepository[] Repositories,
    string? Title = null, Guid? HoldId = null, string? Organization = null, string? TemplateFullName = null);
public sealed record GitHubClassroomStudent(Guid MembershipId, string DisplayName, Guid? UserSub,
    GitHubClassroomEnrollment? Enrollment);
public sealed record GitHubClassroomRepository(Guid Id, Guid? GroupId, string? GroupName, string? FullName,
    string? Url, int? CommitCount, DateTimeOffset? LastCommitAt, IReadOnlyDictionary<long, int>? CommitsByAuthor,
    bool Truncated, string? Error, string? LastCommitMessage = null, string? LastCommitAuthor = null,
    IReadOnlyDictionary<long, DateTimeOffset>? LastCommitByAuthor = null, DateTimeOffset? StartedAtUtc = null);
