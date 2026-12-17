using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using Bunit;
using Mercantec.Tech.Web.Pages.Teacher;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Tests;

public sealed class EvalTeacherUiTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task StudentsAndTeacherPreviewNeverLoadTheWidget(bool teacher, bool preview)
    {
        using var api = new TestApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher, preview);
        var page = context.Render<Eval>();
        Assert.Contains("Denne side er for undervisere", page.Markup);
        Assert.Equal("/eval", page.Find("a").GetAttribute("href"));
        Assert.Empty(page.FindComponents<EvalSession>());
        Assert.Empty(api.Requests);
    }

    [Fact]
    public async Task LoginReturnsToTheChosenTemplateAndLogoutRemovesTheWidget()
    {
        using var api = new TestApi();
        var js = new Widget("Admin");
        await using var context = await LearningUiTestContext.CreateAsync(api,
            configure: services => services.AddSingleton<IJSRuntime>(js));
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        const string path = "/teacher/eval/evaluations/new?templateId=abc-123";
        navigation.NavigateTo(path);
        var page = context.Render<Eval>(p => p.Add(x => x.Path, "evaluations/new"));
        Assert.Equal(["mount evaluations/new?templateId=abc-123"], js.Calls);
        await page.InvokeAsync(context.Auth.LogoutLocalAsync);
        page.WaitForAssertion(() => Assert.Empty(page.FindComponents<EvalSession>()));
        Assert.Equal("/login?returnUrl=" + Uri.EscapeDataString(path), page.Find("a.action").GetAttribute("href"));
        Assert.Equal(["mount evaluations/new?templateId=abc-123", "unmount"], js.Calls);
    }

    [Fact]
    public async Task NavigationPreservesTheSessionUntilSwitchingToStudentPreview()
    {
        using var api = new TestApi();
        var js = new Widget("Teacher");
        await using var context = await LearningUiTestContext.CreateAsync(api,
            configure: services => services.AddSingleton<IJSRuntime>(js));
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/teacher/eval");
        var page = context.Render<Eval>();
        var widget = page.FindComponent<EvalSession>().Instance;
        const string path = "evaluations/demo/results/slideshow";
        widget.Navigate(path);
        Assert.EndsWith("/teacher/eval/" + path, navigation.Uri);
        page.Render(p => p.Add(x => x.Path, path));
        Assert.Equal(["mount ", "navigate " + path], js.Calls);
        foreach (var bad in new[] { "../teacher", "templates/x?to=other", "https://example.test", "evaluations/new?templateId=../" })
            widget.Navigate(bad);
        Assert.EndsWith("/teacher/eval/" + path, navigation.Uri);

        var reply = await widget.Request("PATCH", "/evaluations/demo/status", """{"status":"OPEN"}""");
        Assert.Equal(200, reply.Status);
        Assert.Equal("""{"status":"OPEN"}""", reply.Body);
        foreach (var bad in new[] { "/auth/me", "/templates/../users", "/templates/%2e%2e", "/templates/x?admin=true", "//example.test" })
            Assert.Equal(404, (await widget.Request("GET", bad, null)).Status);

        context.ViewAs.Enter("elev", "Elev i forhåndsvisning");
        page.WaitForAssertion(() => Assert.Empty(page.FindComponents<EvalSession>()));
        Assert.Equal(["mount ", "navigate " + path, "unmount"], js.Calls);
        Assert.Equal(403, (await widget.Request("GET", "/evaluations", null)).Status);
        Assert.Equal(["PATCH /api/teacher/eval/evaluations/demo/status"], api.Requests);
    }

    private sealed class TestApi : HttpMessageHandler
    {
        public readonly List<string> Requests = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(await request.Content!.ReadAsStringAsync(ct))
            };
        }
    }

    private sealed class Widget(string role) : IJSRuntime, IJSObjectReference
    {
        private readonly TestJavaScriptRuntime _browser = new(new JwtSecurityTokenHandler().WriteToken(
            new JwtSecurityToken(claims: [new Claim("sub", LearningUiTestContext.AccountId.ToString()), new Claim("role", role)])));
        public readonly List<string> Calls = [];

        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) =>
            InvokeAsync<T>(identifier, CancellationToken.None, args);

        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken ct, object?[]? args)
        {
            if (identifier == "import")
            {
                Assert.Equal("/assets/eval-teacher/teacher.js", Assert.Single(args!));
                return ValueTask.FromResult((T)(object)this);
            }
            if (identifier == "mount")
            {
                Assert.Equal(3, args!.Length);
                Assert.IsType<DotNetObjectReference<EvalSession>>(args[1]);
            }
            if (identifier is "mount" or "navigate") Calls.Add($"{identifier} {args![^1]}");
            if (identifier == "unmount") Calls.Add(identifier);
            return _browser.InvokeAsync<T>(identifier, ct, args);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
