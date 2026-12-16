using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Mercantec.Tech.Api.Deployments;

// Hints only. No service is ever shown, or assigned to a repository, on the basis of this file.
internal sealed class DokployRestartCache(string? directory, ILogger? log)
{
    internal sealed record Hint(string ServiceHash, string SummaryHash, DateTimeOffset ReadAt, bool Matched);

    private readonly Dictionary<string, Hint> hints = [];
    private readonly string? path = !string.IsNullOrWhiteSpace(directory) && Path.IsPathFullyQualified(directory)
        ? Path.Combine(directory, "dokploy-hints.json") : null;
    private bool loaded;

    internal static string Hash(DokployPayload.Summary summary) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(summary)));

    private static bool Current(Hint hint, DateTimeOffset now) =>
        hint.ReadAt <= now && now - hint.ReadAt < TimeSpan.FromMinutes(45);

    internal async Task LoadAsync(DateTimeOffset now, CancellationToken ct)
    {
        if (loaded || path is null) return;
        try
        {
            if (new FileInfo(path) is { Exists: true, Length: <= 1_048_576 })
            {
                var data = await File.ReadAllBytesAsync(path, ct);
                foreach (var hint in JsonSerializer.Deserialize<Hint?[]>(data) ?? [])
                    if (hint is { ServiceHash.Length: 64, SummaryHash.Length: 64 } && Current(hint, now) &&
                        hint.ServiceHash.All(char.IsAsciiHexDigit) && hint.SummaryHash.All(char.IsAsciiHexDigit))
                        hints[hint.ServiceHash] = hint;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            log?.LogWarning("Dokploy-indekset kunne ikke læses. Henter oplysningerne igen.");
        }
        loaded = true;
    }

    internal Hint? Find(string hash, DateTimeOffset now) =>
        hints.TryGetValue(hash, out var hint) && Current(hint, now) ? hint : null;

    internal void Remember(string hash, DokployPayload.Summary summary, DateTimeOffset at, bool matched)
    {
        if (path is not null) hints[hash] = new(hash, Hash(summary), at, matched);
    }

    internal async Task SaveAsync(IEnumerable<string> active, DateTimeOffset now, CancellationToken ct)
    {
        if (path is null) return;
        var current = active.ToHashSet();
        foreach (var (key, hint) in hints)
            if (!current.Contains(key) || !Current(hint, now)) hints.Remove(key);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(temp, JsonSerializer.SerializeToUtf8Bytes(hints.Values), ct);
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log?.LogWarning("Dokploy-indekset kunne ikke gemmes. Fortsætter med cachen i hukommelsen.");
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
