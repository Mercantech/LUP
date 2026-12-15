using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Ctf.Labs;

public static class CtfLabsRegistration
{
    public static IServiceCollection AddCtfLabs(this IServiceCollection services)
    {
        services.AddHttpClient(nameof(CtfLabRunner), http =>
        {
            http.Timeout = TimeSpan.FromSeconds(10);
            http.MaxResponseContentBufferSize = 16 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false
        }).RemoveAllLoggers();
        services.AddSingleton<CtfLabRunner>();
        services.AddScoped<CtfLabService>();
        services.AddHostedService<CtfLabMaintenance>();
        return services;
    }
}

internal sealed record CtfLabRemote([property: JsonRequired] string State, [property: JsonRequired] DateTime? SavedUtc,
    [property: JsonRequired] bool BackupFailed, DateTime? LastActivityUtc);
internal sealed record CtfLabTicket(string Token);
internal sealed class CtfLabUnavailable : Exception;

public sealed class CtfLabRunner(IHttpClientFactory factory, IConfiguration config, ILogger<CtfLabRunner> log)
{
    private readonly string? _token = config["Ctf:Labs:ControllerToken"];
    private readonly Uri? _controller = Origin(config["Ctf:Labs:ControllerUrl"]);
    private readonly Uri? _access = Origin(config["Ctf:Labs:AccessOrigin"]);

    private static Uri? Origin(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var u) && u.Scheme == "https"
        && u.AbsolutePath == "/" && u.UserInfo == "" && u.Fragment == "" && u.Query == "" ? u : null;

    public bool Configured => _token is { Length: >= 32 and <= 256 } && _token.All(x => x is >= '!' and <= '~')
        && _controller != null && _access != null && _controller != _access;

    public bool CanCheckAccess(string? key)
    {
        if (!Configured || key?.Length != 64) return false;
        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(_token!), "lup-ctf-access-v1"u8);
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(key),
            Encoding.ASCII.GetBytes(Convert.ToHexStringLower(expected)));
    }

    private async Task<T> Send<T>(HttpMethod method, string path, object? body, CancellationToken ct) where T : class
    {
        if (!Configured) throw new CtfLabUnavailable();
        try
        {
            using var client = factory.CreateClient(nameof(CtfLabRunner));
            using var request = new HttpRequestMessage(method, new Uri(_controller!, "v1/" + path));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token!);
            if (body != null) request.Content = JsonContent.Create(body);
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) throw new CtfLabUnavailable();
            if (typeof(T) == typeof(object)) return (T)new object();
            return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct) ?? throw new CtfLabUnavailable();
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is HttpRequestException or JsonException or IOException or OperationCanceledException or NotSupportedException)
        {
            // Do not surface private endpoints, submitted flags or remote messages.
            throw new CtfLabUnavailable();
        }
    }

    internal Task<CtfLabRemote> Start(CtfLabSession row, CtfLabAccess access, CtfLabSettings p, CancellationToken ct)
    {
        if (!CtfLabRules.ValidDigest(access.Lab.ImageDigest)) throw new CtfLabUnavailable();
        var flags = CtfWorkshopContent.Render(access.Version, row.OwnerId).Flags;
        return Send<CtfLabRemote>(HttpMethod.Put, $"sessions/{row.SessionId:D}", new
        {
            workspaceId = row.Id, teamId = row.TeamId, labVersionId = access.Lab.Id, access.Lab.ImageDigest,
            allowedDomains = access.Lab.ApprovedDomains.Split(',', StringSplitOptions.RemoveEmptyEntries),
            web = access.Version.LabWeb, terminal = access.Version.LabTerminal,
            row.ExpiresUtc, p.BackupMinutes, flags
        }, ct);
    }

    internal Task<CtfLabRemote> Action(CtfLabSession row, string action, CtfLabSettings p, CancellationToken ct) =>
        Send<CtfLabRemote>(HttpMethod.Post, $"sessions/{row.SessionId:D}/{action}",
            new { row.ExpiresUtc, p.BackupMinutes }, ct);

    internal Task Purge(CtfLabSession row, CancellationToken ct) =>
        Send<object>(HttpMethod.Delete, $"workspaces/{row.Id:D}", null, ct);

    internal async Task<CtfLabLink> Open(CtfLabSession row, Guid sub, string tool, CancellationToken ct)
    {
        var ticket = await Send<CtfLabTicket>(HttpMethod.Post, "tickets",
            new { workspaceId = row.Id, row.SessionId, viewer = sub, tool }, ct);
        if (ticket.Token is not { Length: >= 32 and <= 256 }
            || ticket.Token.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_'))
            throw new CtfLabUnavailable();
        // Browser redeems this single-use token from the fragment on the isolated access origin.
        return new CtfLabLink(new Uri(_access!, "open#" + ticket.Token).AbsoluteUri);
    }

    public async Task RevokeAsync(Guid oldTeamId, Guid sub)
    {
        if (!Configured) return;
        try { await Send<object>(HttpMethod.Post, "revoke", new { teamId = oldTeamId, viewer = sub }, CancellationToken.None); }
        catch (CtfLabUnavailable)
        {
            // Access checks at the gateway are mandatory even when a revocation was delivered.
            log.LogWarning("CTF gateway could not confirm member revocation. Check gateway connectivity.");
        }
    }
}
