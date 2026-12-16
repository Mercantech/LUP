using System.Net;
using System.Net.Http.Json;
using Mercantec.Tech.Api.Deployments;
using Mercantec.Tech.Contracts;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;

namespace Mercantec.Tech.Api.Tests;

public sealed class DeploymentGitHubTests
{
    private sealed class GitHub : HttpMessageHandler, IHttpClientFactory
    {
        public int Reads { get; private set; }
        public string Redirect { get; set; } = "https://api.github.com/repositories/45";
        public string Login { get; set; } = ProjectGitDefaults.Organization;
        public long Owner { get; set; } = ProjectGitDefaults.OrganizationId;
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            Reads++;
            Assert.Equal(HttpMethod.Get, req.Method);
            Assert.Equal("https://api.github.com", req.RequestUri!.GetLeftPart(UriPartial.Authority));
            Assert.Equal("Bearer", req.Headers.Authorization?.Scheme);
            if (req.RequestUri.AbsolutePath.StartsWith("/repos/"))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.MovedPermanently) { Headers = { Location = new Uri(Redirect) } });
            Assert.Equal("/repositories/45", req.RequestUri.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new {
                id = 45, owner = new { id = Owner, login = Login }, full_name = "Mercantec-GHC/renamed", @private = true
            }) });
        }
    }

    private static DeploymentGitHub Create(GitHub http, IMemoryCache cache) => new(http,
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["ProjectGit:Token"] = "fixture"
        }).Build(), cache);

    [Fact]
    public async Task Private_rename_uses_the_canonical_id_and_shares_cache_across_views()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var http = new GitHub();
        var client = Create(http, cache);
        var identity = await client.LookupAsync("Mercantec-GHC/old", default);
        Assert.Equal(new DeploymentGitIdentity(45, "Mercantec-GHC/renamed"), identity);
        Assert.Equal(identity, await client.LookupAsync("mercantec-ghc/Old", default));
        Assert.Equal(2, http.Reads);
    }

    [Fact]
    public async Task Unrelated_owners_and_external_redirects_cannot_reuse_school_access()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var http = new GitHub { Owner = 10 };
        var client = Create(http, cache);
        Assert.Null(await client.LookupAsync("another/same-name", default));
        Assert.Equal(0, http.Reads);
        Assert.Null(await client.LookupAsync("Mercantec-GHC/a", default));
        http.Owner = ProjectGitDefaults.OrganizationId;
        http.Login = "another";
        Assert.Null(await client.LookupAsync("Mercantec-GHC/b", default));
        http.Redirect = "https://example.org/repositories/45";
        Assert.Null(await client.LookupAsync("Mercantec-GHC/c", default));
        Assert.Equal(5, http.Reads);
    }
}
