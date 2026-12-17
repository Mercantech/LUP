using System.Net.Http.Json;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Learning;
using Mercantec.Tech.Web.Pages.Teacher;

namespace Mercantec.Tech.Web.Tests;

public sealed class TeacherTrialTests
{
    private sealed class RejectHttp : HttpMessageHandler
    {
        public int Count { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Count++;
            throw new InvalidOperationException($"Unexpected request from trial: {request.Method}");
        }
    }

    [Fact]
    public async Task Student_cannot_open_teacher_trial()
    {
        using var api = new RejectHttp();
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<Trial>();
        Assert.Contains("for undervisere", page.Markup);
        Assert.Empty(page.FindAll(".trial"));
        Assert.Equal(0, api.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Teacher_can_switch_members_claim_independently_and_reset_without_any_http(bool preview)
    {
        using var api = new RejectHttp();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true, preview: preview);
        var page = context.Render<Trial>();
        Assert.True(page.Find(".trial-create").HasAttribute("disabled"));
        page.Find(".trial-template").Change("web");
        Assert.Contains("index.html", page.Find(".trial-repo").TextContent);
        page.Find(".trial-create").Click();
        page.Find(".trial-description").Input(string.Concat(Enumerable.Repeat("ord ", 30)));
        page.Find(".trial-project .trial-actions button").Click();
        page.Find(".trial-toast .trial-claim").Click();
        Assert.Contains("40 XP", page.Find(".trial-wallet").TextContent);
        page.Find(".trial-person select").Change("Emil");
        Assert.DoesNotContain("40 XP", page.Find(".trial-wallet").TextContent);
        Assert.Contains("Quest klaret", page.Find(".trial-toast").TextContent);
        page.Find(".trial-reset-all").Click();
        page.Find(".confirm-reset").Click();
        Assert.Empty(page.FindAll(".trial-project, .trial-toast"));
        Assert.NotNull(page.Find(".trial-setup"));
        Assert.Equal(0, api.Count);
    }

    [Fact]
    public async Task Each_pupil_keeps_their_quiz_vote_and_unsubmitted_log_draft()
    {
        using var api = new RejectHttp();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<Trial>();
        page.Find(".trial-template").Change("standard");
        page.Find(".trial-create").Click();
        const string visible = ".trial-attempt:not([hidden]) ";
        page.Find("[data-tab=quiz]").Click();
        page.Find(visible + ".trial-next").Click();
        page.Find("[data-tab=poll]").Click();
        page.Find(visible + ".poll-answer").Click();
        page.Find(visible + ".poll-submit-row button").Click();
        page.Find("[data-tab=log]").Click();
        page.Find(".trial-log").Input("Min kladde");
        page.Find(".trial-person select").Change("Emil");
        Assert.DoesNotContain("Min kladde", page.Find(".trial-log").OuterHtml);
        page.Find("[data-tab=quiz]").Click();
        Assert.Contains("Spørgsmål 1", page.Find(visible + ".trial-progress").TextContent);
        page.Find("[data-tab=poll]").Click();
        Assert.DoesNotContain("gemt lokalt", page.Find(visible + ".poll-submit-row").TextContent);
        page.Find(".trial-person select").Change("Maja");
        Assert.Contains("gemt lokalt", page.Find(visible + ".poll-submit-row").TextContent);
        page.Find("[data-tab=quiz]").Click();
        Assert.Contains("Spørgsmål 2", page.Find(visible + ".trial-progress").TextContent);
        page.Find("[data-tab=log]").Click();
        Assert.Contains("Min kladde", page.Find(".trial-log").OuterHtml);
        Assert.Equal(0, api.Count);
    }

    private sealed class ReadQuest(QuestView task) : HttpMessageHandler
    {
        public int Count { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Count++;
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal($"/api/quests/{task.Id}", request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage { Content = JsonContent.Create(task) });
        }
    }

    [Fact]
    public async Task Linked_task_reads_once_and_keeps_progress_on_refresh_but_clears_on_preview_change()
    {
        var task = new QuestView(Guid.NewGuid(), Guid.NewGuid(), "Dokumentér", "Skriv", "group", true, null,
            true, RewardXp: 7, RewardGold: 3, ProjectRequirement: "readme", ProjectMinWords: 17);
        using var api = new ReadQuest(task);
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        context.Services.GetRequiredService<NavigationManager>().NavigateTo($"/proev-som-elev?quest={task.Id}");
        var page = context.Render<Trial>();
        page.WaitForElement(".trial-template").Change("standard");
        page.Find(".trial-create").Click();
        Assert.Contains("0 af 17 ord", page.Find(".trial-project").TextContent);
        await page.InvokeAsync(context.Auth.OnSharedSessionChanged);
        Assert.NotNull(page.Find(".trial-project"));
        Assert.Equal(1, api.Count);
        await page.InvokeAsync(() => context.ViewAs.EnterCourse("/"));
        page.WaitForElement(".trial-template");
        Assert.Empty(page.FindAll(".trial-project"));
        Assert.Equal(2, api.Count);
    }

    [Fact]
    public void Real_threshold_and_reward_are_copied_but_no_group_or_balance_is_shared_with_a_new_session()
    {
        var task = new QuestView(Guid.NewGuid(), Guid.NewGuid(), "Dokumentér", "Skriv", "group", true, null,
            true, RewardXp: 7, RewardGold: 3, ProjectRequirement: "readme", ProjectMinWords: 10);
        var demo = new TeacherTrial(task);
        demo.Create("Hurtige ræve", true, "standard");
        Assert.False(demo.Complete("readme", "kun en linje"));
        var content = string.Concat(Enumerable.Repeat("ord ", 10));
        Assert.True(demo.Complete("readme", content));
        var goal = Assert.Single(demo.Pending);
        Assert.True(demo.Claim(goal));
        Assert.False(demo.Claim(goal));
        Assert.Equal((7, 3), (demo.Xp, demo.Gold));
        Assert.True(demo.Complete("logbook", "Jeg har testet."));
        demo.Switch("Emil");
        Assert.Equal(goal, Assert.Single(demo.Pending));
        Assert.Equal(0, demo.Xp);
        Assert.False(demo.Complete("readme", content));
        var other = new TeacherTrial(task with { ProjectAutomationPaused = true });
        Assert.Null(other.Group);
        other.Create("Enmandsgruppe", false, "standard");
        Assert.Single(other.Members);
        Assert.False(other.Complete("readme", content));
        Assert.Empty(other.Pending);
    }
}
