using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace Mercantec.Tech.Api.Integrations.GitHub;

public sealed partial class GitHubClassroomClient
{
    public async Task<string?> GetCvContributionAsync(ClassroomGitHubOrganization org, long repositoryId,
        long authorId, DateTimeOffset enrollmentStart, CancellationToken ct)
    {
        var token = await GetTokenAsync(org, ct);
        var repo = await OwnedRepositoryAsync(org, repositoryId, token, ct);
        var login = await GitHubLoginAsync(authorId, token, ct);
        var start = repo.CreatedAt > enrollmentStart ? repo.CreatedAt : enrollmentStart;
        var since = Uri.EscapeDataString(start.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        var path = $"{RepositoryPath(repo.FullName)}/commits?author={login}&since={since}&per_page=100";
        using var response = await SendAsync(HttpMethod.Get, path, token, null, ct, allow: HttpStatusCode.Conflict);
        if (response.StatusCode == HttpStatusCode.Conflict) return null;
        var rows = await ReadAsync<List<CommitRow>>(response, ct);
        var examples = new List<(string? Area, string Topic)>();
        var subjects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            if (row.Author?.Id != authorId || row.Parents is not { Length: <= 1 } ||
                row.At is not { } at || at < start || IsBootstrap(row, at, repo.CreatedAt)) continue;
            var heading = row.Subject ?? "";
            var prefix = Regex.Match(heading, @"^(feat|fix|docs|test|refactor|chore|style|build|ci|perf)(?:\([^)]*\))?!?:\s*", RegexOptions.IgnoreCase);
            var subject = heading[prefix.Length..];
            subject = Regex.Replace(subject, @"\s+", " ").Trim().TrimEnd('.', '!');
            if (subject.Length < 6 || !subject.Contains(' ') || Regex.IsMatch(subject,
                @"^(?:initial commit|first commit|merge (?:branch|pull request)\b.*|update files?|fix bugs?|work in progress|små rettelser)$",
                RegexOptions.IgnoreCase) || !subjects.Add(subject)) continue;
            var area = prefix.Groups[1].Value.ToLowerInvariant() switch
            {
                "feat" => "nye funktioner", "fix" => "fejlrettelser", "docs" => "dokumentation",
                "test" => "test", "refactor" => "forbedring af kodestrukturen", "perf" => "optimering",
                "ci" or "build" => "byggeprocessen", _ => null
            };
            examples.Add((area, "»" + (subject.Length <= 92 ? subject : subject[..92].TrimEnd() + "…") + "«"));
        }
        if (examples.Count == 0) return null;
        var themes = examples.GroupBy(e => e.Area).OrderByDescending(g => g.Count()).ToArray();
        var topics = themes.Select(g => g.First().Topic).Concat(examples.Select(e => e.Topic)).Distinct().Take(2);
        var areas = themes.Where(g => g.Key != null).Select(g => g.Key).Take(2).ToArray();
        var summary = areas.Length == 0 ? "" : $"Jeg arbejdede med {string.Join(" og ", areas)}. ";
        return summary + "Mine ændringer omfattede " + string.Join(" og ", topics) + ".";
    }
}
