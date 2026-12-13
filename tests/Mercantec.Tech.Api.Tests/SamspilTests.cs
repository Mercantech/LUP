using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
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
    public void Question_bank_and_all_test_lengths_match_the_javascript_instrument()
    {
        Assert.Equal(150, SamspilTest.Questions.Count);
        var questions = SamspilTest.Questions.Select((q, i) => new
        {
            id = $"{q.Dimension}-{i / 5 + 1}", dimension = q.Dimension, direction = q.Direction, text = q.Text
        });
        var json = JsonSerializer.Serialize(questions, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        var hash = json.Aggregate(2166136261u, (h, ch) => unchecked((h ^ ch) * 16777619u));
        Assert.Equal(SamspilTest.Instrument, $"samarbejde-{hash:x}");

        // Digest of code=s0,s1,s2,s3,s4 followed by LF from engine.js score() on these 121 inputs.
        var output = new StringBuilder();
        for (int n = 30; n <= 150; n++)
        {
            var answers = Enumerable.Range(0, n).Select(i => (i * i + 3 * i * n + 23) % 7 - 3).ToArray();
            var scores = SamspilTest.Score(answers);
            output.Append(SamspilTest.Code(scores)).Append('=').AppendJoin(',', scores).Append('\n');
        }
        Assert.Equal("30929aee896edf0d126c5317766622a6b5009998b553370b791c02e8f2557735",
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(output.ToString()))));
        Assert.Equal("XXXX", SamspilTest.Code(SamspilTest.Score(new int[30])));
        Assert.Equal("ENTJ", SamspilTest.Code(SamspilTest.Score(SamspilTest.Questions.Select(q => q.Direction * 3).ToArray())));
    }

    [Fact]
    public async Task Attempts_use_the_authenticated_identity_recompute_scores_and_scope_retries_to_the_content()
    {
        var subject = Guid.NewGuid();
        var upstream = new CurrentResult();
        using var http = new HttpClient(upstream);
        SamspilClient.Configure(http, Origin);
        var controller = Controller(http, subject);
        controller.Request.Headers[ProfileNameRules.SubjectHeader] = subject.ToString();
        ((ClaimsIdentity)controller.User.Identity!).AddClaim(new("name", "Ada"));
        var empty = ReadAttempt(await controller.GetTest(default));
        Assert.Null(empty.Result);
        Assert.Empty(empty.Answers);
        Assert.Empty(empty.Scores);

        var input = new SamspilSubmission(Guid.NewGuid(), SamspilTest.Instrument, new int[30]);
        var saved = ReadAttempt(await controller.SaveTest(input, default));
        Assert.Equal(subject, saved.Subject);
        Assert.Equal("XXXX", saved.Result!.Code);
        Assert.Equal(30, saved.Result.Length);
        Assert.Equal(input.Answers, saved.Answers);
        Assert.Equal(new[] { 50, 50, 50, 50, 50 }, saved.Scores);
        Assert.Equal("Ada", upstream.Record.GetProperty("name").GetString());
        Assert.True(upstream.Record.GetProperty("balanced").GetBoolean());
        Assert.Equal(150, upstream.Record.GetProperty("answers").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, upstream.Record.GetProperty("answers")[30].ValueKind);
        var id = upstream.Record.GetProperty("id").GetGuid();
        Assert.NotEqual(input.Id, id);
        var loaded = ReadAttempt(await controller.GetTest(default));
        Assert.Equal(saved.Result, loaded.Result);
        Assert.Equal(saved.Answers, loaded.Answers);
        Assert.DoesNotContain("Ada", JsonSerializer.Serialize(loaded));
        ReadAttempt(await controller.SaveTest(input, default));
        Assert.Equal(id, upstream.Record.GetProperty("id").GetGuid());

        var other = Guid.NewGuid();
        var second = Controller(http, other, "Bearer bob");
        second.Request.Headers[ProfileNameRules.SubjectHeader] = other.ToString();
        ReadAttempt(await second.SaveTest(input, default));
        Assert.NotEqual(id, upstream.Record.GetProperty("id").GetGuid());
        var changed = input with { Answers = SamspilTest.Questions.Select(q => -3 * q.Direction).ToArray() };
        var next = ReadAttempt(await controller.SaveTest(changed, default));
        Assert.NotEqual(id, upstream.Record.GetProperty("id").GetGuid());
        Assert.Equal("ISFP", next.Result!.Code);
        Assert.False(upstream.Record.GetProperty("balanced").GetBoolean());
    }

    [Fact]
    public async Task Invalid_attempts_and_missing_or_wrong_subject_headers_are_never_forwarded()
    {
        using var http = Client(_ => throw new InvalidOperationException());
        var sub = Guid.NewGuid();
        var controller = Controller(http, sub);
        var valid = new SamspilSubmission(Guid.NewGuid(), SamspilTest.Instrument, new int[30]);
        Assert.IsType<ConflictResult>((await controller.GetTest(default)).Result);
        Assert.IsType<ConflictResult>((await controller.SaveTest(valid, default)).Result);
        controller.Request.Headers[ProfileNameRules.SubjectHeader] = Guid.NewGuid().ToString();
        Assert.IsType<ConflictResult>((await controller.GetTest(default)).Result);
        Assert.IsType<ConflictResult>((await controller.SaveTest(valid, default)).Result);
        controller.Request.Headers[ProfileNameRules.SubjectHeader] = sub.ToString();
        foreach (var invalid in new[]
        {
            valid with { Id = Guid.Empty }, valid with { Instrument = "old" }, valid with { Answers = null! },
            valid with { Answers = new int[29] }, valid with { Answers = new int[151] },
            valid with { Answers = [.. valid.Answers, -4] }, valid with { Answers = [4, .. valid.Answers] }
        })
            Assert.IsType<BadRequestResult>((await controller.SaveTest(invalid, default)).Result);
    }

    [Fact]
    public async Task Incorrect_scores_or_unconfirmed_saves_are_not_returned_to_the_student()
    {
        using var http = Client(_ => Json(JsonSerializer.Serialize(new { result = new
        {
            id = Guid.NewGuid(), instrument = SamspilTest.Instrument, code = "INTJ", length = 30,
            createdAt = DateTimeOffset.UtcNow, answers = new int[30], scores = new int[5]
        } })));
        var sub = Guid.NewGuid();
        var controller = Controller(http, sub);
        controller.Request.Headers[ProfileNameRules.SubjectHeader] = sub.ToString();
        Assert.Equal(503, Assert.IsType<StatusCodeResult>((await controller.GetTest(default)).Result).StatusCode);
        var save = await controller.SaveTest(new(Guid.NewGuid(), SamspilTest.Instrument, new int[30]), default);
        Assert.Equal(503, Assert.IsType<StatusCodeResult>(save.Result).StatusCode);
    }

    private static SamspilAttempt ReadAttempt(ActionResult<SamspilAttempt> result) =>
        Assert.IsType<SamspilAttempt>(Assert.IsType<OkObjectResult>(result.Result).Value);

    private sealed class CurrentResult : HttpMessageHandler
    {
        public JsonElement Record { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(Origin + "/api/me/result", request.RequestUri?.AbsoluteUri);
            Assert.Contains(request.Headers.Authorization?.Parameter, new[] { "alice", "bob" });
            if (request.Method == HttpMethod.Put) Record = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
            else Assert.Equal(HttpMethod.Get, request.Method);
            return Json(Record.ValueKind == JsonValueKind.Undefined ? """{"result":null}""" : JsonSerializer.Serialize(new { result = Record }));
        }
    }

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
