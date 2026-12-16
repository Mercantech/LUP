using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Deployments;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GitHubClassroomWorkflowTests
{
    private sealed class DeploymentFixture : IDokployReader, IDeploymentGitHub
    {
        public DeploymentEvent Failure { get; } = new("error", DateTimeOffset.UtcNow, null, null, "Projektet kunne ikke kompileres.");
        public DeploymentEvent Success { get; } = new("done", null, null, DateTimeOffset.UtcNow.AddHours(-1), null);
        public bool Available { get; set; } = true;
        public int Reads { get; private set; }
        public Task<DokployInventory> InventoryAsync(CancellationToken ct) => Task.FromResult(new DokployInventory(
            [new("web", "Web", "Mercantec-GHC/renamed", "main", "prod", ["https://app.example.org"], Failure,
                [Failure, Success], Success),
             new("api", "API", "Mercantec-GHC/renamed", "main", "prod", [], null),
             new("orphan", "Legacy", "Mercantec-GHC/older", "main", "prod", [], null),
             new("foreign", "Other", "not-school/private", "main", null, ["https://out-of-scope.example.org"], null)], Available, DateTimeOffset.UtcNow));
        public Task<DeploymentEvent[]> HistoryAsync(DokployService service, CancellationToken ct)
        {
            Reads++;
            if (!Available) throw new HttpRequestException("RAW PRIVATE DATA");
            return Task.FromResult(new[] { Failure });
        }
        public Task<DeploymentGitIdentity?> LookupAsync(string name, CancellationToken ct) =>
            Task.FromResult<DeploymentGitIdentity?>(name.EndsWith("/renamed") ? new(45, name) : new(77, name));
    }

    private ProjectDeploymentsController Deployments(Guid? user, DeploymentFixture reader, DeploymentMonitoring? monitors = null)
    {
        monitors ??= new(new MonitorTransport(), new ConfigurationBuilder().Build(), TimeProvider.System,
            NullLogger<DeploymentMonitoring>.Instance);
        return new(db, new(db, reader, reader, monitors), reader) { ControllerContext = user.HasValue
            ? As(user.Value).ControllerContext : new ControllerContext { HttpContext = new DefaultHttpContext() } };
    }

    [Fact]
    public async Task Deployment_overview_lists_every_group_and_scoped_services_without_granting_access()
    {
        var original = await CatalogProjectAsync(45, false);
        var empty = await CatalogProjectAsync(null);
        var third = await CatalogProjectAsync(203);
        var backend = new DeploymentFixture();
        Assert.IsType<UnauthorizedResult>(await Deployments(null, backend).List(default));
        var api = Deployments(bob, backend);
        var data = Read<DeploymentOverview>(await api.List(default));
        Assert.False(data.CanManage);
        Assert.Equal(4, data.Projects.Length);
        Assert.Empty(data.Projects.Single(p => p.ProjectId == empty).Repositories);
        Assert.Empty(Assert.Single(data.Projects.Single(p => p.ProjectId == third).Repositories).Services);
        var repo = Assert.Single(data.Projects.Single(p => p.ProjectId == original).Repositories);
        Assert.Equal("https://github.com/Mercantec-GHC/renamed", repo.Url);
        Assert.Equal(2, repo.Services.Length);
        var web = Assert.Single(repo.Services, service => service.Key == "web");
        Assert.Equal(backend.Failure, web.Latest);
        Assert.Equal([backend.Failure, backend.Success], Assert.IsType<DeploymentEvent[]>(web.Recent));
        Assert.Equal(backend.Success, web.LastSuccess);
        Assert.Equal("older", data.Projects.Single(p => p.ProjectId == null).Title);
        var json = JsonSerializer.Serialize(data);
        Assert.DoesNotContain("Intern README", json);
        Assert.DoesNotContain("private beskrivelse", json);
        Assert.DoesNotContain("not-school", json);
        Assert.DoesNotContain(await CatalogAsync(bob), p => p.Path == $"/projects/group/{original:D}");
        Assert.IsType<ForbidResult>(await api.Link(new(repo.FullName, empty, 0), default));
        Assert.IsType<NotFoundObjectResult>(await api.History("foreign", default));
        Assert.Equal(0, backend.Reads);
        Assert.Equal(backend.Failure, Assert.Single(Read<DeploymentEvent[]>(await api.History("web", default))));
        backend.Available = false;
        Assert.False(Read<DeploymentOverview>(await api.List(default)).DokployComplete);
        var failure = Assert.IsType<ObjectResult>(await api.History("web", default));
        Assert.Equal(503, failure.StatusCode);
        Assert.DoesNotContain("RAW", JsonSerializer.Serialize(failure.Value));
    }

    [Fact]
    public async Task Deployment_override_survives_refresh_can_be_reset_and_does_not_change_the_bound_repository()
    {
        var original = await CatalogProjectAsync(45, false);
        var target = await CatalogProjectAsync(null);
        var api = Deployments(teacher, new());
        const string repo = "Mercantec-GHC/renamed";
        Assert.IsType<NoContentResult>(await api.Link(new(repo, target, 0), default));
        db.ChangeTracker.Clear();
        var result = Read<DeploymentOverview>(await api.List(default));
        var moved = Assert.Single(result.Projects.Single(x => x.ProjectId == target).Repositories);
        Assert.True(moved.Manual);
        Assert.Equal(2, moved.Services.Length);
        Assert.Equal(original, (await db.ProjectRepositories.SingleAsync()).ProjectId);
        Assert.Empty(grants);
        Assert.IsType<ConflictObjectResult>(await api.Link(new(repo, null, 0), default));
        Assert.IsType<NoContentResult>(await api.Link(new(repo, null, moved.Version), default));
        var restored = Read<DeploymentOverview>(await api.List(default));
        Assert.False(Assert.Single(restored.Projects.Single(p => p.ProjectId == original).Repositories).Manual);
        Assert.IsType<NotFoundObjectResult>(await api.Link(new("not-school/x", original, 0), default));
        Assert.IsType<NoContentResult>(await api.Link(new("Mercantec-GHC/older", target, 0), default));
        Assert.DoesNotContain(Read<DeploymentOverview>(await api.List(default)).Projects, p => p.ProjectId == null);
    }

    [Fact]
    public async Task Deployment_addresses_support_standalone_repos_and_projects_and_reject_stale_writes()
    {
        var target = await CatalogProjectAsync(null);
        var api = Deployments(teacher, new());
        var student = Deployments(bob, new());
        var address = new SaveDeploymentAddress(null, "Mercantec-GHC/older", "https://Shop.Example.org:443/status");
        Assert.IsType<ForbidResult>(await student.AddAddress(address, default));
        Assert.IsType<BadRequestObjectResult>(await api.AddAddress(address with { ProjectId = target }, default));
        Assert.IsType<NoContentResult>(await api.AddAddress(address, default));
        Assert.IsType<NoContentResult>(await api.AddAddress(new(target, null, address.Url), default));
        var rows = Read<DeploymentOverview>(await student.List(default)).Projects;
        var standalone = rows.Where(p => p.ProjectId == null).SelectMany(p => p.Repositories);
        var item = Assert.Single(standalone.Single(r => r.FullName == address.Repository).Addresses);
        Assert.Equal("https://shop.example.org/status", item.Url);
        Assert.Equal(item.Url, Assert.Single(rows.Single(p => p.ProjectId == target).Addresses).Url);
        var id = item.ManualId!.Value;
        Assert.IsType<NoContentResult>(await api.EditAddress(id, address with { Version = 1, Url = "https://example.org" }, default));
        Assert.IsType<ConflictObjectResult>(await api.RemoveAddress(id, 1, default));
        Assert.IsType<ForbidResult>(await student.RemoveAddress(id, 2, default));
        Assert.IsType<NoContentResult>(await api.RemoveAddress(id, 2, default));
        api.Request.Headers[ProfileNameRules.SubjectHeader] = bob.ToString();
        Assert.IsType<ConflictObjectResult>(await api.AddAddress(address, default));
    }

    [Theory]
    [InlineData("http://public.example.org/")]
    [InlineData("https://127.0.0.1/")]
    [InlineData("https://[::1]/")]
    [InlineData("https://api.localhost/")]
    [InlineData("https://service.internal/")]
    [InlineData("https://service.onion/")]
    [InlineData("https://service.arpa/")]
    [InlineData("https://@example.org/")]
    [InlineData("https://example.org/a b")]
    [InlineData("https://example.org//another.example.org/")]
    [InlineData("https://name:pass@example.org/")]
    [InlineData("https://example.org:8080/")]
    [InlineData("https://example.org?token=value")]
    [InlineData("https://example.org/#foo")]
    public void Deployment_rejects_nonpublic_or_sensitive_addresses(string input) =>
        Assert.Null(DeploymentUrls.Normalize(input));

    private sealed class MonitorTransport : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, false);
        public List<JsonElement> Requests { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            Assert.Equal("/api/integrations/lup/sync", req.RequestUri!.AbsolutePath);
            Assert.True(req.Headers.Contains("X-LUP-Key"));
            Requests.Add(await req.Content!.ReadFromJsonAsync<JsonElement>(ct));
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new MonitorReport([
                new("https://app.example.org/", "online", DateTimeOffset.UtcNow, 83, "reuse"),
                new("https://irrelevant.example.org/", "online", DateTimeOffset.UtcNow, 20, "reuse")])) };
        }
    }

    [Fact]
    public async Task Monitoring_deduplicates_both_sources_and_never_requests_pause_on_partial_data()
    {
        var transport = new MonitorTransport();
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["DeploymentMonitoring:Key"] = new string('a', 40),
            ["DeploymentMonitoring:Mode"] = "preview",
            ["DeploymentMonitoring:BaseUrl"] = "https://uptime.example.org"
        }).Build();
        var monitor = new DeploymentMonitoring(transport, settings, TimeProvider.System, NullLogger<DeploymentMonitoring>.Instance);
        var reader = new DeploymentFixture();
        var inventory = await reader.InventoryAsync(default);
        await monitor.ReconcileAsync(inventory, ["https://app.example.org/", "https://app.example.org"], default);
        var req = Assert.Single(transport.Requests);
        Assert.True(req.GetProperty("preview").GetBoolean());
        Assert.True(req.GetProperty("complete").GetBoolean());
        Assert.Equal(1, req.GetProperty("urls").GetArrayLength());
        Assert.Single(monitor.Snapshot.Items);
        settings["DeploymentMonitoring:Mode"] = "active";
        await monitor.ReconcileAsync(inventory with { Complete = false }, [], default);
        Assert.False(transport.Requests[1].GetProperty("complete").GetBoolean());
        Assert.False(transport.Requests[1].GetProperty("preview").GetBoolean());
        var web = Read<DeploymentOverview>(await Deployments(bob, reader, monitor).List(default))
            .Projects.SelectMany(p => p.Repositories).SelectMany(r => r.Services).Single(s => s.Key == "web");
        Assert.Equal("error", web.Latest?.Status);
        Assert.Equal("online", Assert.Single(web.Addresses).State);
        monitor.Invalidate();
        Assert.False(monitor.Snapshot.Available);
    }
}
