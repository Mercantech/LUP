using System.Net.Http.Headers;
using System.Text.Json.Serialization;

namespace Mercantec.Tech.Api.Integrations.GitHub;

// Server-only credentials. Keep this type out of API responses and structured logs.
public sealed record ClassroomGitHubOrganization(long OrganizationId, string Login, long TeacherGitHubId,
    Guid TeacherSub, [property: JsonIgnore] string ProtectedToken)
{
    public override string ToString() => Login;
}

public sealed record ClassroomGitHubRepository(long Id, string FullName, string HtmlUrl);

public sealed record ClassroomGitHubActivity(DateTimeOffset? LastCommitAt, int CommitCount,
    IReadOnlyDictionary<long, int> CommitsByAuthor, bool Truncated, string? LastCommitMessage = null,
    string? LastCommitAuthor = null, IReadOnlyDictionary<long, DateTimeOffset>? LastCommitByAuthor = null);

public sealed class ClassroomGitHubException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    internal bool RepositoryBecamePrivate { get; init; }
}

public static class GitHubClassroomRegistration
{
    public static IServiceCollection AddGitHubClassroom(this IServiceCollection services)
    {
        services.AddDataProtection();
        services.AddHttpClient<GitHubClassroomClient>(client =>
        {
            client.BaseAddress = new Uri("https://api.github.com/");
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("LUP-GitHub-Classroom/1.0");
            client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
            client.Timeout = TimeSpan.FromSeconds(15);
        }).RedactLoggedHeaders(["Authorization"])
          .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        return services;
    }
}
