using System.Net;
using System.Text.Json;
using Mercantec.Tech.Api.Olc;
using Microsoft.Extensions.Configuration;

namespace Mercantec.Tech.Api.Tests;

public sealed class OlcDeploymentsTests
{
    [Fact]
    public async Task ProjectsAllServicesNewestFirstWithoutPrivateDokployFields()
    {
        using var http = new HttpClient(new Stub(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://dokploy.example/api/deployment.allCentralized", request.RequestUri!.AbsoluteUri);
            Assert.Equal("test-key", Assert.Single(request.Headers.GetValues("x-api-key")));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    {"data":[
                      {"deploymentId":"hidden-1","status":"pending"},
                      {"deploymentId":"hidden-1","application":{"appName":"Elevprojekt"},"title":"Ret forsiden",
                       "status":"building","createdAt":"2026-12-15T10:00:00+01:00"},
                      {"deploymentId":"hidden-2","compose":{"name":"CORE","env":"hidden-env"},
                       "title":"Vis kalenderen","status":"SUCCESS","createdAt":"2026-12-15T09:05:00Z",
                       "startedAt":"2026-12-15T09:06:00Z","finishedAt":"2026-12-15T09:08:00Z",
                       "description":"hidden-details","logs":"hidden-log","error":"hidden-error"},
                      {"deploymentId":"hidden-3","status":"custom","createdAt":"invalid"},
                      {"title":"hidden-no-id"}
                    ]}
                    """)
            };
        }));

        var result = await new OlcDeployments(http, Settings()).ReadAsync(CancellationToken.None);
        Assert.Equal(3, result.Length);
        Assert.Equal(("CORE", "Vis kalenderen", "done"), (result[0].Service, result[0].Title, result[0].Status));
        Assert.Equal(TimeSpan.FromMinutes(2), result[0].FinishedAt - result[0].StartedAt);
        Assert.Equal(("Elevprojekt", "Ret forsiden", "running"), (result[1].Service, result[1].Title, result[1].Status));
        Assert.Equal("unknown", result[2].Status);
        Assert.Null(result[2].CreatedAt);
        Assert.DoesNotContain("hidden", JsonSerializer.Serialize(result));
        Assert.False(http.DefaultRequestHeaders.Contains("x-api-key"));
    }

    [Theory]
    [InlineData("pending", "queued")]
    [InlineData("failed", "error")]
    [InlineData("canceled", "cancelled")]
    [InlineData("in_progress", "running")]
    public async Task SupportsBareArrayAndCoreStatusAliases(string value, string expected)
    {
        using var http = new HttpClient(new Stub(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(new[] { new { deploymentId = "one", status = value } }))
        }));
        var result = await new OlcDeployments(http, Settings()).ReadAsync(CancellationToken.None);
        Assert.Equal(expected, Assert.Single(result).Status);
    }

    [Fact]
    public async Task DistinguishesUpstreamFailuresFromEmptyFeed()
    {
        using var http = new HttpClient(new Stub(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        await Assert.ThrowsAsync<HttpRequestException>(() => new OlcDeployments(http, Settings()).ReadAsync(CancellationToken.None));
        using var invalid = new HttpClient(new Stub(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"error":"unavailable"}""")
        }));
        await Assert.ThrowsAsync<JsonException>(() => new OlcDeployments(invalid, Settings()).ReadAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("http://dokploy.example", "test-key")]
    [InlineData("https://dokploy.example/", "")]
    [InlineData("", "test-key")]
    public async Task RejectsUnsafeOrMissingConfigurationBeforeSending(string url, string key)
    {
        using var http = new HttpClient(new Stub(_ => throw new Exception("Unexpected request.")));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new OlcDeployments(http, Settings(url, key)).ReadAsync(CancellationToken.None));
    }

    private static IConfiguration Settings(string url = "https://dokploy.example/", string key = "test-key") =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Olc:DokployUrl"] = url,
            ["Olc:DokployApiKey"] = key
        }).Build();

    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
