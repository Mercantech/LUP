using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Integrations.GitHub;

public sealed partial class GitHubClassroomClient
{
    // Server configuration is only available to explicitly managed project bindings.
    // The regular Classroom endpoints never expose these as a teacher's credentials.
    internal long ManagedAccountId => long.TryParse(configuration?["ProjectGit:AccountId"], out var id) && id > 0 &&
        !string.IsNullOrWhiteSpace(configuration?["ProjectGit:Token"]) ? id : 0;
    internal bool ManagedGit => ManagedAccountId > 0;
    internal string[] ManagedTemplates => (configuration?["ProjectGit:Templates"] ?? "")
        .Split([',', ';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase).Take(20).ToArray();

    private bool IsManagedCredential(ClassroomGitHubOrganization org) =>
        ManagedGit && org.TeacherSub == Guid.Empty && org.TeacherGitHubId == ManagedAccountId &&
        string.IsNullOrEmpty(org.ProtectedToken) && ProjectGitDefaults.IsDestination(org.OrganizationId, org.Login);
}
