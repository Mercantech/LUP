namespace Mercantec.Tech.Contracts;

public static class ProjectGitDefaults
{
    // Match GitHub's immutable organization ID as well as the login.
    public const string Organization = "Mercantec-GHC";
    public const long OrganizationId = 147827278;
    public const string Url = "https://github.com/orgs/Mercantec-GHC/repositories";
    public const string PublicRepositoriesUrl = Url + "?q=visibility%3Apublic";
    public static bool IsDestination(long organizationId, string login) =>
        organizationId == OrganizationId && string.Equals(login, Organization, StringComparison.OrdinalIgnoreCase);
}

public sealed record SaveProjectGitPolicy(Guid BindingId, bool AllowEmpty, string[] Templates, int Version = 0, bool Paused = false, string? SubjectName = null, bool ManagedGit = false, string[]? ManagedTemplates = null);
public sealed record ProjectGitTemplate(string FullName, string? Description, string[] Files);
public sealed record GroupRepositoryOffer(int Version, bool AllowEmpty, ProjectGitTemplate[] Templates, bool Paused, bool NeedsSetup);
public sealed record GroupRepositoryTree(string FullName, string[] Paths, bool Truncated);
public sealed record ProjectStartFile(string Path, string Content);
public sealed record CreateProjectTemplate(string Name, string? Description, string Readme, ProjectStartFile[] Files, bool PublishPublicly = false);
public sealed record ChooseProjectRepository(string? Template, int Version = -1);
public sealed record ProjectGitMember(string Name, string Status, bool IsMe);
public sealed record ProjectGitDirectory(string Branch, string Path, ProjectGitEntry[] Entries, bool Truncated = false);
public sealed record ProjectGitEntry(string Name, string Type, long Size);
public sealed record ProjectGitFile(string Branch, string Path, string Text)
{
    public const int MaxBytes = 128 * 1024;
}
public sealed record ProjectGitState(string Status, string? Error, string? FullName, string? Url, string? DefaultBranch,
    string? Template, bool AllowEmpty, ProjectGitTemplate[] Templates, int Version, ProjectGitMember[] Members, bool CanEdit,
    bool CanRenameRepository = false, string? SuggestedFullName = null, bool IsPublic = false, DateTimeOffset? TeacherChoiceUtc = null);
public sealed record SaveProjectReadme(string? Sha, string Branch, string Text, bool PullRequest = false);
public sealed record ProjectReadme(string Status, string? Branch, string? Sha, string? Text, string? Author,
    DateTimeOffset? ChangedUtc, DateTimeOffset? CheckedUtc, string? PullRequestUrl, string? Message,
    bool TeacherEdit = false, bool TeacherProposal = false);
