namespace Mercantec.Tech.Contracts;

public sealed record SaveProjectGitPolicy(Guid BindingId, bool AllowEmpty, string[] Templates, int Version = 0, bool Paused = false);
public sealed record ProjectGitTemplate(string FullName, string? Description, string[] Files);
public sealed record ProjectStartFile(string Path, string Content);
public sealed record CreateProjectTemplate(string Name, string? Description, string Readme, ProjectStartFile[] Files);
public sealed record ChooseProjectRepository(string? Template, int Version);
public sealed record ProjectGitMember(string Name, string Status, bool IsMe);
public sealed record ProjectGitState(string Status, string? Error, string? FullName, string? Url, string? DefaultBranch,
    string? Template, bool AllowEmpty, ProjectGitTemplate[] Templates, int Version, ProjectGitMember[] Members, bool CanEdit);
public sealed record SaveProjectReadme(string? Sha, string Branch, string Text, bool PullRequest = false);
public sealed record ProjectReadme(string Status, string? Branch, string? Sha, string? Text, string? Author,
    DateTimeOffset? ChangedUtc, DateTimeOffset? CheckedUtc, string? PullRequestUrl, string? Message);
