using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Microsoft.Extensions.Caching.Memory;

namespace Mercantec.Tech.Api.Deployments;

public sealed record DeploymentGitIdentity(long Id, string FullName);
public interface IDeploymentGitHub
{
    Task<DeploymentGitIdentity?> LookupAsync(string name, CancellationToken ct);
}

// No changes to Classroom, team memberships or repo provisioning on the read path.
public sealed class DeploymentGitHub(IHttpClientFactory clients, IConfiguration configuration, IMemoryCache cache)
    : IDeploymentGitHub
{
    public const string ClientName = "DeploymentGitHub";
    private readonly SemaphoreSlim capacity = new(4);
    public async Task<DeploymentGitIdentity?> LookupAsync(string name, CancellationToken ct)
    {
        if (DeploymentUrls.FullName(name) is not { } valid) return null;
        var key = "deployment:github:" + valid.ToLowerInvariant();
        if (cache.TryGetValue(key, out DeploymentGitIdentity? existing)) return existing;
        var token = configuration["ProjectGit:Token"]?.Trim();
        if (string.IsNullOrEmpty(token)) return null;
        await capacity.WaitAsync(ct);
        try
        {
            if (cache.TryGetValue(key, out existing)) return existing;
            DeploymentGitIdentity? identity;
            try { identity = await ReadAsync(valid, token, ct); }
            catch (Exception ex) when (!ct.IsCancellationRequested &&
                ex is HttpRequestException or JsonException or TaskCanceledException or InvalidOperationException or FormatException)
            { identity = null; }
            cache.Set(key, identity, identity == null ? TimeSpan.FromMinutes(2) : TimeSpan.FromMinutes(15));
            return identity;
        }
        finally { capacity.Release(); }
    }

    private async Task<DeploymentGitIdentity?> ReadAsync(string name, string token, CancellationToken ct)
    {
        using var client = clients.CreateClient(ClientName);
        var url = new Uri("https://api.github.com/repos/" + name);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("LUP-Deployments/1.0");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await client.SendAsync(request, ct);
            if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.PermanentRedirect &&
                response.Headers.Location is { } location && Uri.TryCreate(url, location, out var next) &&
                next.GetLeftPart(UriPartial.Authority) == "https://api.github.com" &&
                next.AbsolutePath.Split('/') is ["", "repositories", var id] && long.TryParse(id, out _))
            {
                url = next;
                continue;
            }
            if (!response.IsSuccessStatusCode) return null;
            var repo = await response.Content.ReadFromJsonAsync<GitRepository>(ct);
            if (repo?.Owner == null || repo.Id <= 0 ||
                !ProjectGitDefaults.IsDestination(repo.Owner.Id, repo.Owner.Login) ||
                DeploymentUrls.FullName(repo.Full_Name) is not { } full) return null;
            return new(repo.Id, full);
        }
        return null;
    }

    private sealed record GitRepository(long Id, string Full_Name, Owner Owner);
    private sealed record Owner(long Id, string Login);
}
