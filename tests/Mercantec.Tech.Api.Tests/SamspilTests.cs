using System.Net;
using System.Security.Claims;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Integrations.Samspil;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Mercantec.Tech.Api.Tests;

public sealed class SamspilTests
{
    private const string Origin = "https://samspil.example.org";

    [Fact]
    public async Task Only_the_own_bearer_and_a_fixed_path_are_sent_and_only_a_summary_is_returned()
    {
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        using var http = Client(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal(Origin + "/api/me/profile-summary", request.RequestUri?.AbsoluteUri);
            Assert.False(request.Headers.Contains("Cookie"));
            Assert.False(request.Headers.Contains(ProfileNameRules.SubjectHeader));
            Assert.Null(request.Content);
            return request.Headers.Authorization?.ToString() switch
            {
                "Bearer alice" => Json("""
                    {"result":{"code":"IXTJ","length":30,"createdAt":"2026-12-11T09:00:00Z",
                      "name":"private","scores":[10,20,30],"answers":[1,2],"id":"private"}}
                    """),
                "Bearer bob" => Json("""{"result":null}"""),
                _ => throw new InvalidOperationException()
            };
        });
        var first = Controller(http, alice, "Bearer alice");
        first.Request.Headers.Cookie = "session=private";
        first.Request.Headers[ProfileNameRules.SubjectHeader] = alice.ToString();
        first.Request.QueryString = new QueryString($"?subject={bob}&url=https://other.example.org");
        var summary = Read(await first.Get(default));
        Assert.Equal(new SamspilProfile(alice, new SamspilResult("IXTJ", 30, DateTimeOffset.Parse("2026-12-11T09:00:00Z"))), summary);
        Assert.Equal(new SamspilProfile(bob, null), Read(await Controller(http, bob, "Bearer bob").Get(default)));
    }

    [Fact]
    public async Task Invalid_identity_or_changed_account_stops_before_contacting_Samspil()
    {
        using var http = Client(_ => throw new InvalidOperationException());
        var subject = Guid.NewGuid();
        var controller = Controller(http, subject);
        controller.Request.Headers[ProfileNameRules.SubjectHeader] = Guid.NewGuid().ToString();
        Assert.IsType<ConflictResult>((await controller.Get(default)).Result);
        controller.HttpContext.User = new ClaimsPrincipal();
        Assert.IsType<UnauthorizedResult>((await controller.Get(default)).Result);
        Assert.IsType<UnauthorizedResult>((await Controller(http, Guid.Empty).Get(default)).Result);
        foreach (var header in new[] { "", "Basic other", "Bearer" })
            Assert.IsType<UnauthorizedResult>((await Controller(http, subject, header).Get(default)).Result);
    }

    [Theory]
    [InlineData("ESTP", true)]
    [InlineData("INFJ", true)]
    [InlineData("XXXX", true)]
    [InlineData("EXFX", true)]
    [InlineData("INTP ", false)]
    [InlineData("EITP", false)]
    [InlineData("xxxx", false)]
    [InlineData(null, false)]
    public void Validates_each_axis_including_the_midpoint(string? code, bool expected) =>
        Assert.Equal(expected, SamspilResult.IsValidCode(code));

    [Fact]
    public async Task Malformed_unavailable_or_redirected_responses_are_not_an_empty_profile_or_a_local_logout()
    {
        Func<HttpRequestMessage, HttpResponseMessage>[] failures =
        [
            _ => Json("not JSON"), _ => Json("null"), _ => Json("{}"),
            _ => Json("""{"result":{"code":"ABCD","length":30,"createdAt":"2026-12-11T09:00:00Z"}}"""),
            _ => Json("""{"result":{"code":"INTJ","length":29,"createdAt":"2026-12-11T09:00:00Z"}}"""),
            _ => Json("""{"result":{"code":"XXXX","length":151,"createdAt":"2026-12-11T09:00:00Z"}}"""),
            _ => Json("""{"result":{"code":"XXXX","length":150}}"""),
            _ => Json("""{"result":null}""" + new string(' ', 4096)),
            _ => new HttpResponseMessage(HttpStatusCode.Redirect),
            _ => new HttpResponseMessage(HttpStatusCode.Unauthorized),
            _ => new HttpResponseMessage(HttpStatusCode.BadGateway),
            _ => throw new HttpRequestException("private"),
            _ => throw new TaskCanceledException("timeout")
        ];
        foreach (var failure in failures)
        {
            using var http = Client(failure);
            var result = await Controller(http, Guid.NewGuid()).Get(default);
            Assert.Equal(503, Assert.IsType<StatusCodeResult>(result.Result).StatusCode);
        }
    }

    [Theory]
    [InlineData("http://samspil.example.org")]
    [InlineData("https://samspil.example.org@other.example.org")]
    [InlineData("https://samspil.example.org/path")]
    [InlineData("https://samspil.example.org/?url=other")]
    [InlineData("https://samspil.example.org/#other")]
    [InlineData(null)]
    public async Task Missing_or_unsafe_origins_never_receive_a_token(string? origin)
    {
        using var http = Client(_ => throw new InvalidOperationException(), origin);
        var result = await Controller(http, Guid.NewGuid()).Get(default);
        Assert.Equal(503, Assert.IsType<StatusCodeResult>(result.Result).StatusCode);
    }

    private static SamspilProfile Read(ActionResult<SamspilProfile> result) =>
        Assert.IsType<SamspilProfile>(Assert.IsType<OkObjectResult>(result.Result).Value);

    private static SamspilController Controller(HttpClient client, Guid sub, string bearer = "Bearer alice")
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", sub.ToString())], "test"))
        };
        context.Request.Headers.Authorization = bearer;
        return new SamspilController(new SamspilClient(client)) { ControllerContext = new() { HttpContext = context } };
    }

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json) };

    private static HttpClient Client(Func<HttpRequestMessage, HttpResponseMessage> respond, string? origin = Origin)
    {
        var http = new HttpClient(new Handler(respond));
        SamspilClient.Configure(http, origin);
        return http;
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(respond(request));
    }
}
