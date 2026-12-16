using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Activity;
using Mercantec.Tech.Web.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class QuestRewardStateTests
{
    private static readonly QuestRewardDto Reward = new(Guid.NewGuid(), "Vis jeres projekt", 25, 100, DateTimeOffset.UtcNow);

    [Fact]
    public async Task Project_event_announces_once_and_dismissal_keeps_reward_in_bell_until_claim()
    {
        using var api = new RewardApi { Available = false };
        await using var context = await LearningUiTestContext.CreateAsync(api, configure: NotificationDropdownTestSupport.Configure);
        var profileRefreshes = 0;
        var balance = context.Render<QuestBalance>(p => p.Add(c => c.BalanceChanged, () => { profileRefreshes++; }));
        var bell = context.Render<NotificationBell>();
        balance.WaitForAssertion(() => Assert.Contains("200 guld", balance.Find(".gold").TextContent));
        Assert.Empty(balance.FindAll(".quest-toast"));
        api.Available = true;
        await balance.InvokeAsync(context.Services.GetRequiredService<ActionCenterChanges>().Notify);
        balance.WaitForAssertion(() => Assert.Contains(Reward.Title, balance.Find(".quest-toast").TextContent));
        balance.Find(".close-rewards").Click();
        await balance.InvokeAsync(context.Services.GetRequiredService<QuestRewardState>().RefreshAsync);
        Assert.Empty(balance.FindAll(".quest-toast"));
        Assert.Equal("optional", bell.Find(".notification-bell").GetAttribute("data-status"));
        bell.Find(".notification-bell").Click();
        Assert.DoesNotContain("Intet mangler", bell.Find(".notification-dropdown").TextContent);
        bell.Find(".claim-button").Click();
        balance.WaitForAssertion(() => Assert.Contains("225 guld", balance.Find(".gold").TextContent));
        Assert.Contains("800 XP", balance.Find(".xp").TextContent);
        Assert.Empty(bell.FindAll(".claim-button"));
        Assert.Equal("clear", bell.Find(".notification-bell").GetAttribute("data-status"));
        Assert.Equal(1, profileRefreshes);
        Assert.Equal(1, api.Posts);
    }

    [Fact]
    public async Task A_slow_read_or_double_click_cannot_reopen_or_pay_a_claim_twice()
    {
        using var api = new RewardApi();
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var state = context.Services.GetRequiredService<QuestRewardState>();
        await state.RefreshAsync();
        var readGate = api.ReadGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var stale = state.RefreshAsync();
        var animation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = state.ClaimAsync(Reward.QuestId, _ => animation.Task);
        await state.ClaimAsync(Reward.QuestId, _ => throw new InvalidOperationException("Duplicate claim"));
        Assert.Equal(Reward.QuestId, state.Claiming);
        Assert.Equal(200, state.Overview!.Gold);
        animation.SetResult();
        await first;
        readGate.SetResult();
        await stale;
        Assert.Equal(225, state.Overview.Gold);
        Assert.Equal(800, state.Overview.Xp);
        Assert.Empty(state.Overview.Pending);
        Assert.Equal(1, api.Posts);
    }

    [Fact]
    public async Task A_full_wallet_is_retryable_and_a_receipt_paid_in_another_tab_does_not_fly()
    {
        using var api = new RewardApi { Full = true };
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var state = context.Services.GetRequiredService<QuestRewardState>();
        await state.RefreshAsync();
        await state.ClaimAsync(Reward.QuestId, _ => throw new InvalidOperationException());
        Assert.Contains("fuld", state.ClaimError);
        Assert.True(state.IsPending(Reward.QuestId));
        api.Full = false;
        api.Paid = true;
        await state.ClaimAsync(Reward.QuestId, _ => throw new InvalidOperationException());
        Assert.Empty(state.Overview!.Pending);
        Assert.Null(state.FailedClaim);
        Assert.Contains("allerede", state.Announcement);
    }

    [Fact]
    public async Task Preview_drops_the_old_balance_and_cannot_claim_for_a_student()
    {
        using var api = new RewardApi();
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var state = context.Services.GetRequiredService<QuestRewardState>();
        await state.RefreshAsync();
        Assert.NotNull(state.Notice);
        context.ViewAs.Enter("another", "Anden elev", authSub: Guid.NewGuid());
        await state.RefreshAsync();
        await state.ClaimAsync(Reward.QuestId, _ => throw new InvalidOperationException());
        Assert.Null(state.Overview);
        Assert.Null(state.Notice);
        Assert.Equal(0, api.Posts);
    }

    private sealed class RewardApi : HttpMessageHandler
    {
        public bool Available = true, Paid, Full;
        public int Posts;
        public TaskCompletionSource? ReadGate;
        private QuestRewardOverviewDto Snapshot => new(LearningUiTestContext.AccountId, Paid ? 225 : 200,
            Paid ? 800 : 700, Available && !Paid ? [Reward] : [], Paid ? [Reward.QuestId] : []);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken ct)
        {
            var path = message.RequestUri!.AbsolutePath;
            if (path == "/api/me/actions") return Json(new ActionCenterSnapshot(DateTimeOffset.UtcNow, []));
            if (path == "/api/quest-rewards/me")
            {
                var response = Json(Snapshot);
                if (ReadGate != null) await ReadGate.Task;
                return response;
            }
            Assert.Equal(HttpMethod.Post, message.Method);
            Assert.Equal($"/api/quest-rewards/{Reward.QuestId:D}/claim", path);
            Assert.Equal(LearningUiTestContext.AccountId.ToString("D"), Assert.Single(message.Headers.GetValues("X-LUP-Reward-Subject")));
            Posts++;
            if (Full) return new(HttpStatusCode.Conflict) { Content = JsonContent.Create(new { error = "wallet_limit" }) };
            var claimed = !Paid;
            Paid = true;
            return Json(new QuestRewardClaimDto(claimed, Snapshot));
        }
        private static HttpResponseMessage Json<T>(T body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
    }
}
