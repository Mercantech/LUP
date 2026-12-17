using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Integrations.Evaluations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Mercantec.Tech.Api.Tests;

public sealed class EvalControllerTests
{
    [Fact]
    public async Task AnonymousLookupAndSubmissionShareNoSessionOrTracking()
    {
        var requests = new List<string>();
        var headers = new List<string>();
        JsonElement submission = default;
        await using var target = Server().Build();
        target.Run(async context =>
        {
            var request = context.Request;
            requests.Add($"{request.Method} {request.Path}{request.QueryString}");
            headers.AddRange(request.Headers.Keys);
            context.Response.Cookies.Append("session", "upstream");
            if (request.Method == "GET")
            {
                var question = new
                {
                    id = "q", type = "TEXT", text = "Hvad fungerede?", required = true, stableKey = "q",
                    showWhen = new { anyOf = new[] { new { sourceKey = "intro", op = "choiceEquals", choiceIndexes = new[] { 0 } } } },
                    internalNote = "private"
                };
                await context.Response.WriteAsJsonAsync(new
                {
                    id = "id", title = "Demo", classLabel = "H4", code = "DEMO42", open = true, status = "OPEN",
                    teacher = "private", questions = new[] { question },
                    sections = new[] { new { id = "s", title = "Praksis", questions = new[] { question } } }
                });
                return;
            }
            submission = await request.ReadFromJsonAsync<JsonElement>();
            context.Response.StatusCode = 201;
            await context.Response.WriteAsJsonAsync(new { id = "receipt", submittedAt = DateTimeOffset.UtcNow, extra = "private" });
        });
        await target.StartAsync();
        await using var api = await StartApi(target);
        using var browser = new HttpClient { BaseAddress = new Uri(api.Urls.Single()) };
        using var lookup = await browser.GetAsync("api/eval/demo42");
        Assert.Equal(HttpStatusCode.OK, lookup.StatusCode);
        Assert.True(lookup.Headers.CacheControl?.NoStore);
        Assert.False(lookup.Headers.Contains("Set-Cookie"));
        var response = await lookup.Content.ReadFromJsonAsync<JsonElement>();
        Assert.DoesNotContain("private", response.GetRawText());
        var when = response.GetProperty("sections")[0].GetProperty("questions")[0].GetProperty("showWhen");
        Assert.Equal("choiceEquals", when.GetProperty("anyOf")[0].GetProperty("op").GetString());
        Assert.Equal(JsonValueKind.Null, response.GetProperty("questions")[0].GetProperty("scaleMin").ValueKind);

        browser.DefaultRequestHeaders.Add("Authorization", "Bearer example");
        browser.DefaultRequestHeaders.Add("Cookie", "session=student");
        browser.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2.1");
        browser.DefaultRequestHeaders.Add("baggage", "student=example");
        using var sent = await browser.PostAsJsonAsync("api/eval/demo42/responses?tracking=example", new
        {
            answers = new object[] {
                new { questionId = "intro", choiceIndexes = new[] { 0 } },
                new { questionId = "q", textValue = "Øvelserne" },
                new { questionId = "matrix", matrixItemIndex = 0, scaleValue = 0 }
            }
        });
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        Assert.True(sent.Headers.CacheControl?.NoStore);
        Assert.DoesNotContain("private", await sent.Content.ReadAsStringAsync());
        Assert.Equal(["GET /api/public/evaluations/by-code/DEMO42", "POST /api/public/evaluations/DEMO42/responses"], requests);
        foreach (var header in new[] { "Authorization", "Cookie", "X-Forwarded-For", "baggage", "traceparent", "tracestate" })
            Assert.DoesNotContain(header, headers, StringComparer.OrdinalIgnoreCase);
        Assert.Single(submission.EnumerateObject());
        var answers = submission.GetProperty("answers");
        Assert.Equal(0, answers[0].GetProperty("choiceIndexes")[0].GetInt32());
        Assert.Equal("Øvelserne", answers[1].GetProperty("textValue").GetString());
        Assert.Equal(0, answers[2].GetProperty("scaleValue").GetInt32());
        Assert.Equal(0, answers[2].GetProperty("matrixItemIndex").GetInt32());
    }

    [Fact]
    public async Task InvalidInputStaysLocalAndUnconfirmedSubmissionIsNeverRetried()
    {
        var calls = 0;
        await using var target = Server().Build();
        target.Run(async context =>
        {
            calls++;
            if (context.Request.Path.Value!.EndsWith("MISSING")) context.Response.StatusCode = 404;
            else if (context.Request.Path.Value.EndsWith("REDIRECT")) context.Response.Redirect("/private");
            else if (context.Request.Path.Value.Contains("/CLOSED/"))
            {
                context.Response.StatusCode = 400;
                await context.Response.WriteAsJsonAsync(new { message = "Evalueringen er ikke åben for besvarelse" });
            }
            else await context.Response.WriteAsJsonAsync(new { success = true });
        });
        await target.StartAsync();
        await using var api = await StartApi(target);
        using var browser = new HttpClient { BaseAddress = new Uri(api.Urls.Single()) };
        const string send = "api/eval/TEST/responses";
        var answers = new[] { new { questionId = "q", textValue = "Godt" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.GetAsync("api/eval/a-bc")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync(send, new { answers, email = "test" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync(send,
            new { answers = new[] { new { questionId = "q", sub = "test" } } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync(send,
            new { answers = new[] { new { questionId = "q", textValue = "private", scaleValue = 1 } } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync(send, new { answers = Array.Empty<object>() })).StatusCode);
        Assert.Equal(0, calls);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync("api/eval/MISSING")).StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, (await browser.GetAsync("api/eval/REDIRECT")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync("api/eval/CLOSED/responses", new { answers })).StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, (await browser.PostAsJsonAsync(send, new { answers })).StatusCode);
        Assert.Equal(4, calls);
    }

    [Theory]
    [InlineData("DRAFT")]
    [InlineData("CLOSED")]
    public async Task OnlyOpenEvaluationsCanExposeQuestions(string status)
    {
        await using var target = Server().Build();
        target.Run(context => context.Response.WriteAsJsonAsync(new
        {
            id = "id", title = "Demo", classLabel = "H4", code = "DEMO42", open = false, status,
            sections = new[] { new { id = "private" } }, questions = new[] { new { id = "private" } }
        }));
        await target.StartAsync();
        await using var api = await StartApi(target);
        using var browser = new HttpClient { BaseAddress = new Uri(api.Urls.Single()) };
        var lookup = await browser.GetFromJsonAsync<JsonElement>("api/eval/DEMO42");
        Assert.Equal(status, lookup.GetProperty("status").GetString());
        Assert.False(lookup.GetProperty("open").GetBoolean());
        Assert.False(lookup.TryGetProperty("sections", out _));
        Assert.False(lookup.TryGetProperty("questions", out _));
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
        builder.Services.AddControllers().AddApplicationPart(typeof(EvalController).Assembly);
        builder.Services.AddPublicEvaluations(target.Urls.Single() + "/api");
        var app = builder.Build();
        app.UseRateLimiter();
        app.MapControllers();
        await app.StartAsync();
        return app;
    }
}
