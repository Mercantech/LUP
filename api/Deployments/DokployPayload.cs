using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Deployments;

// Dokploy's detail responses contain source credentials, environment variables and raw errors.
// Project a small allow-list while the response is open. Never retain JSON or arbitrary messages.
internal static partial class DokployPayload
{
    internal sealed record Summary(string? Environment, string? LastDeployAt, string? Name, string? Status,
        string? ProjectId);
    internal sealed record SearchItem(string Id, bool Candidate);
    internal sealed record SearchPage(int Total, SearchItem[] Items);

    public static Dictionary<(string Kind, string Id), Summary> Overview(JsonElement json)
    {
        var result = new Dictionary<(string, string), Summary>();
        foreach (var row in json.EnumerateArray())
            if (Text(row, "id") is { } id && Text(row, "type") is { } kind && kind is "application" or "compose")
                result[(kind, id)] = new(Label(row, "environmentName"), Text(row, "lastDeployAt"),
                    Label(row, "name"), Text(row, "status"), Text(row, "projectId"));
        return result;
    }

    public static SearchPage Search(JsonElement json, string kind)
    {
        if (!json.TryGetProperty("items", out var items) || !json.TryGetProperty("total", out var total)
            || !total.TryGetInt32(out var count) || count < 0)
            throw new JsonException();
        return new(count, items.EnumerateArray().Select(row => new SearchItem(
            Text(row, kind + "Id") ?? throw new JsonException(), Text(row, "sourceType") is null or "github" or "git"))
            .ToArray());
    }

    public static DokployService? Service(JsonElement row, string kind, string id, string key, string? environment)
    {
        if (Text(row, kind + "Id") != id) throw new JsonException();
        var type = Text(row, "sourceType") ?? throw new JsonException();
        string? fullName;
        if (type == "github")
        {
            fullName = DeploymentUrls.FullName(Text(row, "owner") + "/" + Text(row, "repository"));
        }
        else if (type == "git" && Text(row, "customGitUrl") is { } url && GitHubUrl().Match(url) is { Success: true } match)
        {
            var path = match.Groups[1].Value;
            fullName = DeploymentUrls.FullName(path.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? path[..^4] : path);
        }
        else return null;
        if (fullName is null) return null;

        if (!row.TryGetProperty("domains", out var domains) || !row.TryGetProperty("deployments", out var deployments))
            throw new JsonException();
        var urls = domains.EnumerateArray().Select(PublicUrl).OfType<string>()
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        // The embedded events are not ordered by Dokploy. Do not infer branch or commit from a title.
        var history = History(deployments, kind, id);
        var recent = history.Where(e => e.AttemptTime().HasValue).Take(5).ToArray();
        // A successful build may have been queued before a newer attempt or predate the five shown.
        var lastSuccess = history.Where(e => e.Status == "done" && e.ReleaseTime().HasValue)
            .MaxBy(e => e.ReleaseTime());
        return new(key, Label(row, "name") ?? fullName, fullName,
            Label(row, type == "git" ? "customGitBranch" : "branch"), environment, urls,
            history.FirstOrDefault(), recent, lastSuccess);
    }

    private static string? PublicUrl(JsonElement domain)
    {
        if (!domain.TryGetProperty("enabled", out var enabled) || enabled.ValueKind != JsonValueKind.True
            || Text(domain, "previewDeploymentId") is not null || Text(domain, "host") is not { } host
            || Uri.CheckHostName(host) != UriHostNameType.Dns) return null;
        var path = Text(domain, "path") ?? "/";
        if (!path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal)) return null;
        // TLS may terminate at the public Cloudflare edge even when Dokploy serves HTTP internally.
        return DeploymentUrls.Normalize($"https://{host}{path}");
    }

    public static DeploymentEvent[] History(JsonElement rows, string kind, string id)
    {
        Dictionary<string, DeploymentEvent> events = [];
        foreach (var row in rows.EnumerateArray())
        {
            if (Text(row, kind + "Id") != id || Text(row, "previewDeploymentId") is not null ||
                row.TryGetProperty("isPreviewDeployment", out var preview) && preview.ValueKind == JsonValueKind.True)
                continue;
            var eventId = Text(row, "deploymentId") ?? throw new JsonException();
            var status = Text(row, "status")?.ToLowerInvariant() switch
            {
                "done" or "success" => "done",
                "running" or "in_progress" or "building" => "running",
                "queued" or "pending" => "queued",
                "error" or "failed" => "error",
                "cancelled" or "canceled" => "cancelled",
                _ => "unknown"
            };
            events[eventId] = new(status, Date(row, "createdAt"), Date(row, "startedAt"), Date(row, "finishedAt"),
                status == "error" ? FailureReason(row) : null);
        }
        return events.Values.OrderByDescending(x => x.AttemptTime())
            .ThenByDescending(x => x.StartedAt).ToArray();
    }

    // Only classify a dedicated provider error. A title or description may be a commit message.
    // Never return the matched text, fragments from it or any log content.
    private static string FailureReason(JsonElement row)
    {
        const string unknown = "Deployment mislykkedes. Dokploy oplyste ingen genkendelig årsag.";
        if (Text(row, "errorMessage") is not { Length: <= 4096 } reason) return unknown;
        bool Contains(string value) => reason.Contains(value, StringComparison.OrdinalIgnoreCase);
        if (Contains("no space left on device") || Contains("disk quota exceeded"))
            return "Der var ikke nok ledig diskplads til deployment.";
        if (Contains("port is already allocated") || Contains("address already in use") || Contains("EADDRINUSE"))
            return "En port var allerede i brug.";
        if (Contains("couldn't find remote ref") || Contains("could not read from remote repository") ||
            Contains("repository not found") || Contains("git clone failed"))
            return "Dokploy kunne ikke hente koden fra GitHub.";
        if (Contains("manifest unknown") || Contains("pull access denied") || Contains("failed to pull image"))
            return "Docker kunne ikke hente containerimaget.";
        if (Contains("failed to read dockerfile") || Contains("dockerfile: no such file or directory"))
            return "Docker kunne ikke læse projektets Dockerfile.";
        if (Contains("no configuration file provided") || Contains("compose file not found"))
            return "Docker kunne ikke finde Compose-filen.";
        if (Contains("health check failed") || Contains("healthcheck failed") ||
            Contains("did not become healthy") || Contains("container is unhealthy"))
            return "En container bestod ikke sit sundhedstjek.";
        if (Contains("context deadline exceeded") || Contains("timed out") || Contains("i/o timeout"))
            return "Tidsgrænsen for en del af deployment blev overskredet.";
        if (Contains("failed to solve") || Contains("docker build failed") || Contains("failed to build image"))
            return "Docker kunne ikke bygge containerimaget.";
        return unknown;
    }

    private static string? Text(JsonElement row, string field) =>
        row.TryGetProperty(field, out var item) && item.ValueKind == JsonValueKind.String &&
        item.GetString() is { Length: > 0 } value ? value : null;

    private static string? Label(JsonElement row, string field) =>
        Text(row, field)?.Trim() is { Length: > 0 and <= 200 } value && !value.Any(char.IsControl) ? value : null;

    private static DateTimeOffset? Date(JsonElement row, string field) =>
        DateTimeOffset.TryParse(Text(row, field), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
            ? date : null;

    [GeneratedRegex(@"\A(?:https://github\.com/|git@github\.com:|ssh://git@github\.com/)([a-zA-Z0-9-]+/[a-zA-Z0-9._-]{1,104})/?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GitHubUrl();
}
