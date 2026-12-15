using System.IO.Compression;
using System.Net;
using System.Text.RegularExpressions;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Ctf.Labs;

public static partial class CtfLabRules
{
    public const long MaxArchive = 20 * 1024 * 1024;
    public const string InvalidArchive = "Brug en ZIP med en Dockerfile i roden, højst 500 filer og samlet højst 100 MB efter udpakning.";

    [GeneratedRegex(@"\Ahttps://github\.com/[a-zA-Z0-9][a-zA-Z0-9-]{0,38}/[a-zA-Z0-9_-][a-zA-Z0-9._-]{0,99}/commit/[0-9a-fA-F]{40}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Commit();
    [GeneratedRegex(@"\Asha256:[0-9a-f]{64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Digest();
    [GeneratedRegex(@"\A(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Host();

    public static bool ValidCommit(string? url) => url is { Length: <= 240 } && Commit().IsMatch(url);
    public static bool ValidDigest(string? digest) => digest is { Length: 71 } && Digest().IsMatch(digest);

    public static bool TryDomains(string? value, out string[] domains)
    {
        domains = [];
        if (value is { Length: > 2400 }) return false;
        domains = (value ?? "").ToLowerInvariant().Split([',', ';', ' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        return domains.Length <= 10 && domains.All(x => x.Length <= 253 && Host().IsMatch(x)
            && !IPAddress.TryParse(x, out _) && x[(x.LastIndexOf('.') + 1)..] is not ("local" or "localhost" or "internal" or "arpa" or "home" or "lan" or "onion" or "test" or "invalid"));
    }

    // Only inspect the bounded archive directory. LUP never extracts, builds or runs submitted files.
    public static bool ValidZip(Stream input)
    {
        if (input.Length is <= 0 or > MaxArchive) return false;
        try
        {
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, true);
            long remaining = 100 * 1024 * 1024;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var dockerfile = false;
            foreach (var entry in zip.Entries)
            {
                var name = entry.FullName;
                if (name.Length is 0 or > 300 || name.Contains('\\') || name.Contains(':')
                    || name.Any(char.IsControl) || name.TrimEnd('/').Split('/').Any(s => s is "" or "." or "..")
                    || !names.Add(name) || names.Count > 500 || entry.Length < 0 || entry.Length > remaining
                    || ((entry.ExternalAttributes >> 12) & 15) is not (0 or 4 or 8)) return false;
                remaining -= entry.Length;
                if (name == "Dockerfile" && entry.Length > 0) dockerfile = true;
            }
            return dockerfile;
        }
        catch (InvalidDataException) { return false; }
        finally { input.Position = 0; }
    }

    public static bool ValidSettings(CtfLabSettings p) =>
        p.LifetimeMinutes is >= 1 and <= 1440 && p.ExtensionMinutes is >= 1 and <= 1440
        && p.WarningMinutes >= 0 && p.WarningMinutes < p.LifetimeMinutes
        && p.BackupMinutes is >= 1 and <= 1440 && p.BackupMinutes <= p.LifetimeMinutes
        && p.CompetitionDays is >= 1 and <= 3650 && p.PracticeDays is >= 1 and <= 3650
        && p.Capacity is >= 1 and <= 10000;

    public static DateTime Limit(DateTime proposed, DateTime? deadline) =>
        deadline is { } end && proposed > end ? end : proposed;

    // A delayed close acknowledgement must not extend access to competition files.
    public static DateTime? DeleteAfter(CtfLabSession row, CtfLabSettings p) =>
        row.DeadlineUtc is { } end ? end.AddDays(p.CompetitionDays)
            : row.State == "stopped" ? row.LastActivityUtc.AddDays(p.PracticeDays) : null;

    public static bool Expired(CtfLabSession row, DateTime now) =>
        row.ExpiresUtc <= now || row.DeadlineUtc <= now;
}
