using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Deployments;

public static class DeploymentUrls
{
    // Only public HTTPS destinations are eligible. DNS and network address checks are
    // also performed in UptimeDaddy, where the actual connection is made.
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 1024 ||
            value.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c is '\\' or '#' or '?' or '@') ||
            !Uri.TryCreate(value, UriKind.Absolute, out var url) ||
            url.Scheme != Uri.UriSchemeHttps || !url.IsDefaultPort ||
            url.UserInfo.Length != 0 || url.HostNameType != UriHostNameType.Dns || url.IsLoopback ||
            url.AbsolutePath.StartsWith("//", StringComparison.Ordinal)) return null;
        var host = url.IdnHost.ToLowerInvariant();
        var parts = host.Split('.');
        if (parts.Length < 2 || parts[^1] is "localhost" or "internal" or "local" or "home" or "lan" or "invalid" or
                "test" or "arpa" or "onion" or "example" ||
            host.Length > 253 || parts.Any(l => l.Length is 0 or > 63 || l[0] == '-' || l[^1] == '-' ||
                l.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')) || !parts[^1].Any(char.IsAsciiLetter))
            return null;
        var result = $"https://{host}{url.AbsolutePath}";
        return result.Length <= 1024 ? result : null;
    }

    public static string? FullName(string? name)
    {
        if (name?.Split('/') is not [var org, var repo] ||
            !org.Equals(ProjectGitDefaults.Organization, StringComparison.OrdinalIgnoreCase) ||
            repo.Length is 0 or > 100 || repo is "." or ".." ||
            repo.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '_'))) return null;
        return $"{ProjectGitDefaults.Organization}/{repo}";
    }
}
