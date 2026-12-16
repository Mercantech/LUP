using System.Globalization;
using System.Net;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Integrations.GitHub;

public sealed partial class GitHubClassroomClient
{
    private sealed record TemplateTreeItem(string? Path, string? Type);
    private sealed record TemplateTreeResult(TemplateTreeItem?[]? Tree, bool Truncated);

    // Fetch only public metadata and the tree for the current default branch. The
    // request never follows a URL in the response, opens a blob or resolves a link.
    internal async Task<GroupRepositoryTree> PublicTemplateTreeAsync(string fullName, CancellationToken ct)
    {
        var path = RepositoryPath(fullName);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            var repo = await PublicPreviewPartAsync<Repository>(path, 256 * 1024, budget.Token);
            if (repo.Id <= 0 || repo.Owner is not { Id: > 0 } || !Same(fullName, repo.FullName)
                || !repo.IsTemplate || !MatchesVisibility(repo, true))
                throw new ClassroomGitHubException(409, "Repositoryet er ikke længere en offentlig GitHub-skabelon.");
            var branch = repo.DefaultBranch;
            if (string.IsNullOrWhiteSpace(branch) || branch.Length > 255 || branch.Any(char.IsWhiteSpace)
                || branch.Contains("..") || !branch.Split('/').All(ValidGitName))
                throw new ClassroomGitHubException(409, "Skabelonens standardsgren kunne ikke bekræftes.");

            var tree = await PublicPreviewPartAsync<TemplateTreeResult>(
                $"{path}/git/trees/{Uri.EscapeDataString(branch)}?recursive=1", 8 * 1024 * 1024, budget.Token);
            if (tree.Tree == null) throw new ClassroomGitHubException(502, "GitHub returnerede ikke et filtræ.");
            return PreviewPaths(fullName, tree);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ClassroomGitHubException(503, "GitHub svarede ikke i tide. Prøv igen.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            throw new ClassroomGitHubException(502, "GitHubs svar var for stort eller kunne ikke læses. Prøv igen.");
        }
    }

    private async Task<T> PublicPreviewPartAsync<T>(string path, int maxBytes, CancellationToken ct)
    {
        using var response = await http.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MovedPermanently or HttpStatusCode.Found)
                throw new ClassroomGitHubException(409, "Skabelonen eller dens standardsgren er ikke offentligt tilgængelig.");
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                throw new ClassroomGitHubException(429, "GitHub tillader ikke flere opslag lige nu. Prøv igen senere.");
            throw new ClassroomGitHubException(502, "GitHub kunne ikke vise skabelonen. Prøv igen.");
        }
        await response.Content.LoadIntoBufferAsync(maxBytes, ct);
        return await ReadAsync<T>(response, ct);
    }

    private static GroupRepositoryTree PreviewPaths(string fullName, TemplateTreeResult tree)
    {
        const int maxEntries = 300, maxCharacters = 24000;
        var entries = new HashSet<string>(StringComparer.Ordinal);
        var truncated = tree.Truncated;
        var length = 0;
        foreach (var item in tree.Tree!)
        {
            if (item?.Path is not { Length: > 0 and <= 400 } path || item.Type is not ("tree" or "blob"))
            {
                truncated = true;
                continue;
            }
            var parts = path.Split('/');
            if (parts.Length > 16 || parts.Any(UnsafePart))
            {
                truncated = true;
                continue;
            }
            // Include missing parents when the upstream tree is partial. A trailing
            // slash marks a folder. Never send absolute paths or conflicting nodes.
            var parent = "";
            for (var i = 0; i < parts.Length; i++)
            {
                var name = parent + parts[i];
                var folder = i < parts.Length - 1 || item.Type == "tree";
                var entry = folder ? name + "/" : name;
                if (entries.Contains(folder ? name : name + "/"))
                {
                    truncated = true;
                    break;
                }
                if (!entries.Contains(entry))
                {
                    if (entries.Count == maxEntries || length + entry.Length > maxCharacters)
                        return new(fullName, entries.Order(StringComparer.Ordinal).ToArray(), true);
                    entries.Add(entry);
                    length += entry.Length;
                }
                parent = entry;
            }
        }
        return new(fullName, entries.Order(StringComparer.Ordinal).ToArray(), truncated);
    }

    private static bool UnsafePart(string part) =>
        !ValidGitName(part) || part.Length > 255 || part != part.Trim() ||
        part.Any(c => char.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator
            or UnicodeCategory.ParagraphSeparator || c is ':' or '<' or '>');
}
