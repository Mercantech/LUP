using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class SamspilWorkspaceTests
{
    private static readonly Guid Subject = LearningUiTestContext.AccountId;
    private static readonly string DraftKey = $"samspil:{Subject:D}:{SamspilTest.Instrument}";

    [Fact]
    public void Home_previews_all_sixteen_stories_in_the_selected_situation_without_changing_answers()
    {
        using var api = new TestApi();
        using var context = CreateContext(api, [1, 2]);
        var page = context.Render<SamspilWorkspace>(p => p.Add(c => c.Subject, Subject));
        Assert.Contains("Fortsæt testen", page.Find(".sp-cover .sp-primary").TextContent);
        page.FindAll(".sp-topics button")[2].Click();
        var links = new HashSet<string>();
        for (int i = 0; i < 4; i++)
        {
            var cards = page.FindAll(".sp-episode");
            Assert.Equal(4, cards.Count);
            foreach (var card in cards)
            {
                var href = card.GetAttribute("href")!;
                Assert.EndsWith("?tema=3", href);
                Assert.True(links.Add(href));
                Assert.EndsWith("-3.webp", card.QuerySelector("img")!.GetAttribute("src"));
            }
            page.Find(".sp-paging button:last-child").Click();
        }
        Assert.Equal(16, links.Count);
        Assert.Empty(api.Submissions);
        Assert.DoesNotContain("sessionStorage.setItem", context.JSInterop.Invocations.Identifiers);
    }

    [Fact]
    public void Gallery_opens_the_requested_scene_and_keeps_the_chosen_one_in_the_next_link()
    {
        using var context = new BunitContext();
        var gallery = context.Render<SamspilGallery>(p => p.Add(c => c.TypeCode, "INTJ").Add(c => c.Topic, 2));
        Assert.Equal("Under pres", gallery.Find(".story-choices [aria-pressed=true]").TextContent.Trim());
        gallery.FindAll(".story-choices button")[1].Click();
        Assert.Equal("/samspil/typer/INTP?tema=2", gallery.Find(".type-nav a:last-child").GetAttribute("href"));
    }

    [Fact]
    public async Task Quiz_restores_the_next_question_and_lets_the_student_revise_answers_before_pausing()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        int[]? paused = null;
        var initial = new int[29];
        var quiz = context.Render<SamspilQuiz>(p => p.Add(c => c.Subject, Subject)
            .Add(c => c.InitialAnswers, initial)
            .Add(c => c.OnPause, (int[] answers) => { paused = answers; }));
        Assert.Equal(SamspilTest.Questions[29].Text, quiz.Find("#samspil-statement").TextContent);
        Assert.Empty(quiz.FindAll(".quiz-finish"));
        Assert.True(quiz.Find(".quiz-next").HasAttribute("disabled"));
        Assert.Equal(new[] { "3", "2", "1", "0", "-1", "-2", "-3" },
            quiz.FindAll("[role=radiogroup] input[type=radio][aria-label]").Select(r => r.GetAttribute("value")));

        await quiz.Find("input[value='-3']").ChangeAsync(new() { Value = true });
        Assert.Equal(SamspilTest.Questions[30].Text, quiz.Find("#samspil-statement").TextContent);
        Assert.False(quiz.Find(".quiz-finish").HasAttribute("disabled"));
        var write = Assert.Single(context.JSInterop.Invocations["sessionStorage.setItem"]);
        Assert.Equal(DraftKey, write.Arguments[0]);
        Assert.Equal(JsonSerializer.Serialize(initial.Append(-3)), write.Arguments[1]);

        quiz.Find(".quiz-back").Click();
        Assert.True(quiz.Find("input[value='-3']").HasAttribute("checked"));
        quiz.Find(".scale").KeyDown("ArrowLeft");
        quiz.Find("input[value='-2']").Change(true);
        Assert.Equal(SamspilTest.Questions[29].Text, quiz.Find("#samspil-statement").TextContent);
        quiz.Find(".scale").KeyDown("Enter");
        Assert.Equal(SamspilTest.Questions[30].Text, quiz.Find("#samspil-statement").TextContent);
        quiz.Find(".quiz-pause").Click();
        Assert.Equal(initial.Append(-2).ToArray(), paused);
        Assert.DoesNotContain("sessionStorage.removeItem", context.JSInterop.Invocations.Identifiers);
    }

    [Fact]
    public void Full_draft_stops_at_150_and_a_new_subject_does_not_inherit_the_answers()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        int[]? submitted = null;
        var initial = Enumerable.Repeat(1, 150).ToArray();
        var quiz = context.Render<SamspilQuiz>(p => p.Add(c => c.Subject, Subject)
            .Add(c => c.InitialAnswers, initial)
            .Add(c => c.OnFinish, (int[] answers) => { submitted = answers; }));
        Assert.Equal(SamspilTest.Questions[149].Text, quiz.Find("#samspil-statement").TextContent);
        Assert.Empty(quiz.FindAll(".quiz-next"));
        quiz.Find("input[value='0']").Change(true);
        quiz.Find(".quiz-finish").Click();
        Assert.Equal(initial.Take(149).Append(0).ToArray(), submitted);
        Assert.Equal(1, initial[^1]);
        quiz.Render(p => p.Add(c => c.Subject, Guid.NewGuid()).Add(c => c.InitialAnswers, Array.Empty<int>()));
        Assert.Equal(SamspilTest.Questions[0].Text, quiz.Find("#samspil-statement").TextContent);
        Assert.Empty(quiz.FindAll("input[checked], .quiz-finish"));
    }

    [Fact]
    public void Retry_reuses_the_submission_and_only_a_confirmed_save_clears_the_draft_and_opens_the_result()
    {
        using var api = new TestApi { Status = HttpStatusCode.ServiceUnavailable };
        var answers = Enumerable.Repeat(0, 30).ToArray();
        using var context = CreateContext(api, answers);
        var nav = context.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/samspil/test");
        var page = context.Render<SamspilWorkspace>(p => p.Add(c => c.Subject, Subject).Add(c => c.Section, "test"));
        Assert.Empty(api.Submissions);
        page.Find(".quiz-finish").Click();
        page.WaitForAssertion(() => Assert.Contains("Prøv igen", page.Find(".quiz-error").TextContent));
        var first = Assert.Single(api.Submissions);
        Assert.NotEqual(Guid.Empty, first.Id);
        Assert.Equal(SamspilTest.Instrument, first.Instrument);
        Assert.Equal(answers, first.Answers);
        Assert.EndsWith("/samspil/test", nav.Uri);
        Assert.DoesNotContain("sessionStorage.removeItem", context.JSInterop.Invocations.Identifiers);

        api.Status = HttpStatusCode.OK;
        page.Find(".quiz-finish").Click();
        page.WaitForAssertion(() => Assert.EndsWith("/samspil/resultat", nav.Uri));
        Assert.Equal(2, api.Submissions.Count);
        Assert.Equal(first.Id, api.Submissions[1].Id);
        Assert.Equal(new[] { DraftKey, DraftKey + ":submission" },
            context.JSInterop.Invocations["sessionStorage.removeItem"].Select(i => i.Arguments[0]?.ToString()));
        page.Render(p => p.Add(c => c.Subject, Subject).Add(c => c.Section, "resultat"));
        Assert.Contains("Midterprofil", page.Find(".sp-result").TextContent);
        Assert.Equal(5, page.FindAll(".samspil-insights .dimension").Count);
        Assert.Equal("/student/cv?samspil=1", page.Find(".sp-result a.sp-primary").GetAttribute("href"));
        Assert.Equal(0, api.Reads);
    }

    [Fact]
    public void Reload_after_a_lost_response_uses_the_previous_submission_id()
    {
        var id = Guid.NewGuid();
        using var api = new TestApi();
        using var context = CreateContext(api, new int[30]);
        context.JSInterop.Setup<string?>("sessionStorage.getItem", DraftKey + ":submission").SetResult(id.ToString());
        var page = context.Render<SamspilWorkspace>(p => p.Add(c => c.Subject, Subject).Add(c => c.Section, "test"));
        page.Find(".quiz-finish").Click();
        page.WaitForAssertion(() => Assert.Equal(id, Assert.Single(api.Submissions).Id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Workspace_keeps_the_draft_if_the_server_returns_another_account_or_other_answers(bool otherAccount)
    {
        using var api = new TestApi { OtherAccount = otherAccount, OtherAnswers = !otherAccount };
        using var context = CreateContext(api, new int[30]);
        var page = context.Render<SamspilWorkspace>(p => p.Add(c => c.Subject, Subject).Add(c => c.Section, "test"));
        page.Find(".quiz-finish").Click();
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".quiz-error[role=alert]")));
        Assert.DoesNotContain("sessionStorage.removeItem", context.JSInterop.Invocations.Identifiers);
        Assert.Empty(page.FindAll(".sp-result, a[href*='student/cv']"));
        Assert.False(page.Find(".quiz-finish").HasAttribute("disabled"));
    }

    [Fact]
    public void Continuing_a_saved_test_requires_confirmation_before_replacing_a_draft()
    {
        using var api = new TestApi();
        using var context = CreateContext(api, [1, 2]);
        context.JSInterop.Setup<bool>("confirm", _ => true).SetResult(false);
        var page = context.Render<SamspilWorkspace>(p => p.Add(c => c.Subject, Subject).Add(c => c.Section, "resultat"));
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".sp-result button.sp-ghost")));
        page.Find(".sp-result button.sp-ghost").Click();
        Assert.Single(context.JSInterop.Invocations["confirm"]);
        Assert.DoesNotContain("sessionStorage.setItem", context.JSInterop.Invocations.Identifiers);
        Assert.Empty(api.Submissions);
        Assert.Equal(1, api.Reads);
    }

    private static BunitContext CreateContext(TestApi api, int[] draft)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.JSInterop.Setup<string?>("sessionStorage.getItem", DraftKey).SetResult(JsonSerializer.Serialize(draft));
        context.Services.AddSingleton(new HttpClient(api) { BaseAddress = new Uri("https://app.example/api/") });
        return context;
    }

    private sealed class TestApi : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public bool OtherAccount { get; init; }
        public bool OtherAnswers { get; init; }
        public int Reads { get; private set; }
        public List<SamspilSubmission> Submissions { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.AbsolutePath == "/api/me/samspil")
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new SamspilProfile(Subject, null)) };
            Assert.Equal("/api/me/samspil/test", request.RequestUri!.AbsolutePath);
            Assert.Equal(Subject.ToString(), Assert.Single(request.Headers.GetValues(ProfileNameRules.SubjectHeader)));
            int[] answers;
            if (request.Method == HttpMethod.Put)
            {
                var submission = await request.Content!.ReadFromJsonAsync<SamspilSubmission>(ct);
                Assert.NotNull(submission);
                Submissions.Add(submission);
                if (Status != HttpStatusCode.OK) return new(Status);
                answers = submission.Answers.ToArray();
                if (OtherAnswers) answers[0] = 3;
            }
            else
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                Reads++;
                answers = new int[30];
            }
            var scores = SamspilTest.Score(answers);
            var result = new SamspilResult(SamspilTest.Code(scores), answers.Length, DateTimeOffset.UtcNow);
            var body = new SamspilAttempt(OtherAccount ? Guid.NewGuid() : Subject, result, answers, scores);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
        }
    }
}
