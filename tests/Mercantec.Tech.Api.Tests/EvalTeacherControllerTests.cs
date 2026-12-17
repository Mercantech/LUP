using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Integrations.Evaluations;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Mercantec.Tech.Api.Tests;

public sealed class EvalTeacherControllerTests
{
    [Fact]
    public async Task OnlyTeachersWithAnAccountCanReachThePrivateService()
    {
        var calls = new List<string>();
        await using var target = Server().Build();
        target.Run(async context =>
        {
            var request = context.Request;
            calls.Add($"{request.Method} {request.Path} {request.Headers.Authorization}");
            foreach (var header in new[] { "Cookie", "X-Role", "X-Forwarded-For", "baggage", "traceparent", "tracestate" })
                Assert.False(request.Headers.ContainsKey(header));
            context.Response.Cookies.Append("session", "private");
            if (request.Method == "GET")
            {
                await context.Response.WriteAsJsonAsync(new[] { new { id = "a" } });
                return;
            }
            await context.Response.WriteAsJsonAsync(await request.ReadFromJsonAsync<JsonElement>());
        });
        await target.StartAsync();
        await using var api = await StartApi(target);
        using var browser = new HttpClient { BaseAddress = new Uri(api.Urls.Single() + "/api/teacher/eval/") };
        browser.DefaultRequestHeaders.Add("Cookie", "session=browser");
        browser.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2.1");
        browser.DefaultRequestHeaders.Add("baggage", "example");
        browser.DefaultRequestHeaders.Add("X-Role", "Admin");
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("evaluations")).StatusCode);
        foreach (var role in new[] { "Student", "NoSub", "EmptySub" })
        {
            browser.DefaultRequestHeaders.Authorization = new("Bearer", role);
            Assert.Equal(HttpStatusCode.Forbidden, (await browser.GetAsync("evaluations")).StatusCode);
        }
        Assert.Empty(calls);
        browser.DefaultRequestHeaders.Authorization = new("Bearer", "Teacher");
        using var lookup = await browser.GetAsync("evaluations");
        Assert.Equal(HttpStatusCode.OK, lookup.StatusCode);
        Assert.True(lookup.Headers.CacheControl?.NoStore);
        Assert.False(lookup.Headers.Contains("Set-Cookie"));
        Assert.Equal("a", (await lookup.Content.ReadFromJsonAsync<JsonElement>())[0].GetProperty("id").GetString());
        browser.DefaultRequestHeaders.Authorization = new("Bearer", "Admin");
        using var edit = await browser.PatchAsJsonAsync("evaluations/a/status", new { status = "CLOSED" });
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        Assert.Equal("CLOSED", (await edit.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        Assert.Equal(["GET /evaluations Bearer Teacher", "PATCH /evaluations/a/status Bearer Admin"], calls);
    }

    [Fact]
    public async Task InvalidInputStaysLocalAndOwnershipFailuresAndRedirectsAreNotRetried()
    {
        var calls = 0;
        await using var target = Server().Build();
        target.Run(context =>
        {
            calls++;
            if (context.Request.Path.Value!.EndsWith("foreign")) context.Response.StatusCode = 403;
            else context.Response.Redirect("/private");
            return Task.CompletedTask;
        });
        await target.StartAsync();
        await using var api = await StartApi(target);
        using var browser = new HttpClient { BaseAddress = new Uri(api.Urls.Single() + "/api/teacher/eval/") };
        browser.DefaultRequestHeaders.Authorization = new("Bearer", "Underviser");
        foreach (var path in new[] { "evaluations?user=other", "templates/x%2Fy", "evaluations/x/ai/report",
            "public/evaluations/by-code/TEST", "auth/me", "health", "templates//x" })
            Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.DeleteAsync("evaluations/a/status")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync("evaluations", "not an object")).StatusCode);
        Assert.Equal(0, calls);
        Assert.Equal(HttpStatusCode.Forbidden, (await browser.DeleteAsync("templates/foreign")).StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, (await browser.GetAsync("templates/redirect")).StatusCode);
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData("http://lup-eval-internal:3001/", true, true)]
    [InlineData("http://127.0.0.1:8089/", true, true)]
    [InlineData("https://eval.mercantec.tech/api/", true, false)]
    [InlineData("https://lup-eval-internal.example/", true, false)]
    [InlineData("http://lup-eval-internal:3001/other", false, false)]
    [InlineData("http://lup-eval-internal:3001/?url=other", false, false)]
    [InlineData("http://lup-eval-internal:3001@other/", false, false)]
    [InlineData("", false, false)]
    public void CredentialsMayOnlyBeSentToThePrivateService(string url, bool anonymous, bool teacher)
    {
        var services = new ServiceCollection();
        services.AddEvaluations(url);
        using var scope = services.BuildServiceProvider();
        var clients = scope.GetRequiredService<IHttpClientFactory>();
        using var student = clients.CreateClient(PublicEvaluations.Name);
        using var admin = clients.CreateClient(EvaluationClients.Teacher);
        Assert.Equal(anonymous, student.BaseAddress is not null);
        Assert.Equal(teacher, admin.BaseAddress is not null);
    }

    [Theory]
    [InlineData("GET", "/evaluations/x/results/summary")]
    [InlineData("GET", "/evaluations/x/results/responses")]
    [InlineData("POST", "/evaluations/x/ai/builder-chat")]
    [InlineData("POST", "/evaluations/x/ai/report")]
    [InlineData("POST", "/evaluations/x/ai/texts")]
    [InlineData("PUT", "/evaluations/x/structure")]
    [InlineData("PATCH", "/evaluations/x/status")]
    [InlineData("POST", "/templates/from-evaluation/id_1-a")]
    public void OnlyTheDocumentedVerbIsAllowedOnSubresources(string method, string path)
    {
        foreach (var verb in new[] { "GET", "POST", "PUT", "PATCH", "DELETE" })
            Assert.Equal(verb == method, EvaluationRoutes.IsTeacherEndpoint(verb, path));
    }

    private static WebApplicationBuilder Server()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        return builder;
    }

    private static async Task<WebApplication> StartApi(WebApplication target)
    {
        var builder = Server();
        builder.Services.AddControllers().AddApplicationPart(typeof(EvalTeacherController).Assembly);
        builder.Services.AddEvaluations(target.Urls.Single());
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, TestAuth>("test", _ => { });
        builder.Services.AddAuthorization();
        var app = builder.Build();
        app.MapControllers();
        await app.StartAsync();
        return app;
    }

    private sealed class TestAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (Request.Headers.Authorization.ToString().Split(' ') is not ["Bearer", var identity])
                return Task.FromResult(AuthenticateResult.NoResult());
            var role = identity is "NoSub" or "EmptySub" ? "Teacher" : identity;
            var claims = new ClaimsIdentity([new Claim("role", role)], Scheme.Name);
            if (identity != "NoSub")
                claims.AddClaim(new Claim("sub", (identity == "EmptySub" ? Guid.Empty : Guid.NewGuid()).ToString()));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(claims), Scheme.Name)));
        }
    }
}
