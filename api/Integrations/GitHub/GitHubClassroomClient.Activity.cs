using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Mercantec.Tech.Api.Integrations.GitHub;

public sealed partial class GitHubClassroomClient
{
    private sealed record CommitPerson(DateTimeOffset? Date, string? Name);
    private sealed record CommitText(string? Message, CommitPerson? Author, CommitPerson? Committer);
    private sealed record CommitRow(Account? Author, CommitText? Commit, JsonElement[]? Parents)
    {
        private CommitText Details => Commit ?? throw new ClassroomGitHubException(502, "GitHub returnerede ufuldstændige commitoplysninger.");
        public DateTimeOffset? At => Details.Committer?.Date ?? Details.Author?.Date;
        public string? Subject => Details.Message?.Split('\n', 2)[0].Trim();
        public string? AuthorName => Author?.Login ?? Details.Author?.Name;
    }

    public async Task<ClassroomGitHubActivity> GetActivityAsync(ClassroomGitHubOrganization org, long repositoryId,
        DateTimeOffset since, CancellationToken ct)
    {
        var token = await GetTokenAsync(org, ct);
        var repo = await OwnedRepositoryAsync(org, repositoryId, token, ct);
        var path = RepositoryPath(repo.FullName) + "/commits";
        var start = repo.CreatedAt > since ? repo.CreatedAt : since;
        var from = Uri.EscapeDataString(start.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        var counts = new Dictionary<long, int>();
        var dates = new Dictionary<long, DateTimeOffset>();
        var count = 0;
        var truncated = false;
        CommitRow? latest = null;
        const int maxPages = 10;
        for (var page = 1; page <= maxPages; page++)
        {
            using var response = await SendAsync(HttpMethod.Get, $"{path}?since={from}&per_page=100&page={page}",
                token, null, ct, allow: HttpStatusCode.Conflict);
            if (response.StatusCode == HttpStatusCode.Conflict) // GitHub uses 409 for an empty Git repository.
                return new(null, 0, counts, false, LastCommitByAuthor: dates);

            var commits = await ReadAsync<List<CommitRow>>(response, ct);
            latest ??= commits.FirstOrDefault();
            foreach (var row in commits)
            {
                if (row.At is not { } at || at < start || IsBootstrap(row, at, repo.CreatedAt)) continue;
                count++;
                if (row.Author?.Id is not > 0) continue;
                var id = row.Author.Id;
                counts[id] = counts.GetValueOrDefault(id) + 1;
                if (!dates.TryGetValue(id, out var last) || at > last) dates[id] = at;
            }
            if (!HasNext(response)) break;
            truncated = page == maxPages;
        }
        if (latest is null)
        {
            using var response = await SendAsync(HttpMethod.Get, $"{path}?per_page=1", token, null, ct, allow: HttpStatusCode.Conflict);
            if (response.IsSuccessStatusCode) latest = (await ReadAsync<List<CommitRow>>(response, ct)).FirstOrDefault();
        }
        return new(latest?.At, count, counts, truncated, latest?.Subject,
            latest?.AuthorName, dates);
    }

    private static bool IsBootstrap(CommitRow row, DateTimeOffset date, DateTimeOffset createdAt) =>
        row.Parents is { Length: 0 } && (date - createdAt).Duration() <= TimeSpan.FromMinutes(2) &&
        Regex.IsMatch(row.Subject ?? "", @"^(initial commit|create .* from .*template|first commit)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
