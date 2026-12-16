using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Integrations.Lectio;
using Mercantec.Tech.Api.Services;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Mercantec.Tech.Api.Tests;

public sealed class LectioStudentErrorTests
{
    private const string InternalDetails = "<html>Lectio-Collector https://lc.mags.dk/private</html>";
    private const string OwnProfile = """{"lectio":{"lectioId":"123"}}""";

    [Theory]
    [InlineData("me", 401)]
    [InlineData("student", 404)]
    [InlineData("candidates", 503)]
    [InlineData("link", 403)]
    [InlineData("owner", 502)]
    [InlineData("plan", 429)]
    public async Task StudentKeepsHttpStatusWithoutUpstreamDetails(string operation, int status)
    {
        using var http = Client(path => operation == "plan" && path == "/api/me"
            ? new(HttpStatusCode.OK) { Content = new StringContent(OwnProfile) }
            : new((HttpStatusCode)status) { Content = new StringContent(InternalDetails) });
        var controller = Controller(http);
        var result = await (operation switch
        {
            "me" => controller.Me(default),
            "student" => controller.MyStudent(default),
            "candidates" => controller.LectioCandidates(default),
            "link" => controller.Link(new("123", null), default),
            "owner" or "plan" => controller.Studieplan("123", default),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        });
        AssertSafeError(result, status);
    }

    [Fact]
    public async Task NetworkFailuresTimeoutsAndMalformedResponsesAreSafe()
    {
        using var offline = Client(_ => throw new HttpRequestException(InternalDetails));
        using var timeout = Client(_ => throw new TaskCanceledException(InternalDetails));
        using var invalid = Client(_ => new(HttpStatusCode.OK) { Content = new StringContent(InternalDetails) });
        AssertSafeError(await Controller(offline).Link(new("123", null), default), 502);
        AssertSafeError(await Controller(timeout).LectioCandidates(default), 504);
        AssertSafeError(await Controller(invalid).Studieplan("123", default), 502);
    }

    [Fact]
    public async Task CallerCancellationIsNotConvertedToAnUpstreamFailure()
    {
        using var cancellation = new CancellationTokenSource();
        using var http = Client(_ =>
        {
            cancellation.Cancel();
            throw new TaskCanceledException();
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Controller(http).Me(cancellation.Token));
    }

    [Fact]
    public async Task StudentStillGetsOwnProfileAndCannotReadOtherPlansOrTheTeacherList()
    {
        using var http = Client(path =>
        {
            Assert.Equal("/api/me", path);
            return new(HttpStatusCode.OK) { Content = new StringContent(OwnProfile) };
        });
        var controller = Controller(http);
        Assert.Equal(OwnProfile, Assert.IsType<ContentResult>(await controller.Me(default)).Content);
        Assert.IsType<ForbidResult>(await controller.Studieplan("456", default));
        Assert.IsType<ForbidResult>(await controller.Programmeringselever(default));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TeacherSiteIsOnlySuppliedToTeachers(bool teacher)
    {
        using var http = Client(_ => new(HttpStatusCode.OK) { Content = new StringContent(OwnProfile) });
        var controller = Controller(http, teacher);
        var result = Assert.IsType<ContentResult>(await controller.Me(default));
        Assert.Equal(OwnProfile, result.Content);
        Assert.Equal("private, no-store", controller.Response.Headers.CacheControl.ToString());
        var site = controller.Response.Headers[LectioTeacherSite.Header].SingleOrDefault();
        Assert.Equal(teacher ? "https://teacher.example.test" : null, site);
    }

    [Fact]
    public void TeacherLinksUseOnlyTheConfiguredHttpsOrigin()
    {
        var options = new LectioOptions { BaseUrl = "https://teacher.example.test/api/?internal=value", TeacherWebUrl = "" };
        Assert.Equal("https://teacher.example.test", options.TeacherOrigin);
        options.TeacherWebUrl = "https://staff.example.test/";
        Assert.Equal("https://staff.example.test", options.TeacherOrigin);
        options.TeacherWebUrl = "http://internal.test/";
        Assert.Null(options.TeacherOrigin);
    }

    [Fact]
    public async Task TeacherRetainsLinkDiagnostics()
    {
        using var http = Client(_ => new(HttpStatusCode.Conflict) { Content = new StringContent(InternalDetails) });
        var controller = Controller(http, teacher: true);
        var result = Assert.IsType<ObjectResult>(await controller.Link(new("123", Guid.NewGuid()), default));
        Assert.Equal(409, result.StatusCode);
        Assert.Equal(InternalDetails, result.Value);
    }

    private static void AssertSafeError(IActionResult action, int status)
    {
        var result = Assert.IsType<ObjectResult>(action);
        Assert.Equal(status, result.StatusCode);
        Assert.Equal("""{"error":"lectio_unavailable"}""", JsonSerializer.Serialize(result.Value));
    }

    private static LectioController Controller(HttpClient http, bool teacher = false)
    {
        var identity = new ClaimsIdentity("test");
        identity.AddClaim(new("sub", Guid.NewGuid().ToString()));
        if (teacher) identity.AddClaim(new(ClaimTypes.Role, "Underviser"));
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        context.Request.Headers.Authorization = "Bearer validated-token";
        return new(new LectioCollectorClient(http, NullLogger<LectioCollectorClient>.Instance), new MembershipClaimService(null!),
            Options.Create(new LectioOptions { TeacherWebUrl = "https://teacher.example.test" }))
        { ControllerContext = new() { HttpContext = context } };
    }

    private static HttpClient Client(Func<string, HttpResponseMessage> respond) =>
        new(new Source(respond)) { BaseAddress = new("https://example.test/api/") };

    private sealed class Source(Func<string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(respond(request.RequestUri!.AbsolutePath));
    }
}
