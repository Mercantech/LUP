using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class ActionCenterTests
{
    private sealed class NewsClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task News_shares_only_first_names_and_real_awards_with_other_signed_in_accounts()
    {
        var clock = new NewsClock(_now);
        var feed = new AchievementFeed(clock);
        AchievementNewsController Controller(Guid? sub) => new(_db, feed) { ControllerContext = Api(sub).ControllerContext };
        Assert.IsType<UnauthorizedResult>(await Controller(null).Get(default));
        Assert.IsType<UnauthorizedResult>(await Controller(Guid.Empty).Get(default));

        _db.ProfileNames.Add(new ProfileName { UserSub = _student, DisplayName = "Anna-Sofie Efternavn" });
        _peerMember.DisplayName = "Noah Privat";
        _db.AccountBadges.AddRange(
            new AccountBadge { UserSub = _student, Status = "earned", BadgeId = "playtest", Rank = 2,
                Evidence = "Fortroligt", UpdatedUtc = _now.UtcDateTime.AddSeconds(-12), NoticeRead = true },
            new AccountBadge { UserSub = _peer, Status = "pending", BadgeId = "sql", Rank = 1, UpdatedUtc = _now.UtcDateTime },
            new AccountBadge { UserSub = _peer, Status = "declined", BadgeId = "api", Rank = 1, UpdatedUtc = _now.UtcDateTime },
            new AccountBadge { UserSub = _peer, Status = "earned", BadgeId = "friday", Rank = 1, UpdatedUtc = _now.UtcDateTime.AddMinutes(-5) });
        _db.QuestGoldAwards.AddRange(
            new QuestGoldAward { UserSub = _peer, QuestId = Guid.NewGuid(), Title = "Privat quest", Gold = 5, AwardedAtUtc = _now.AddSeconds(-7) },
            new QuestGoldAward { UserSub = _peer, QuestId = Guid.NewGuid(), Gold = 5, AwardedAtUtc = _now.AddDays(-1), ClaimedAtUtc = _now });
        await _db.SaveChangesAsync();

        var result = Assert.IsType<OkObjectResult>(await Controller(Guid.NewGuid()).Get(default));
        var news = Assert.IsType<AchievementNews>(result.Value);
        Assert.Collection(news.Stories,
            quest => { Assert.Equal("Noah", quest.FirstName); Assert.Null(quest.BadgeId); },
            badge => { Assert.Equal("Anna-Sofie", badge.FirstName); Assert.Equal("playtest", badge.BadgeId); Assert.Equal(2, badge.Rank); });
        var json = JsonSerializer.Serialize(news);
        foreach (var secret in new[] { "Privat", "Fortroligt", "Efternavn", _peer.ToString(), _student.ToString() })
            Assert.DoesNotContain(secret, json);
        Assert.Equal("Noah", Assert.Single((await feed.ReadAsync(_db, _student, default)).Stories).FirstName);
        Assert.Equal("Anna-Sofie", Assert.Single((await feed.ReadAsync(_db, _peer, default)).Stories).FirstName);

        clock.Now = _now.AddSeconds(287);
        Assert.Equal(2, (await feed.ReadAsync(_db, _teacher, default)).Stories.Length);
        clock.Now = _now.AddSeconds(288);
        Assert.Equal("Noah", Assert.Single((await feed.ReadAsync(_db, _teacher, default)).Stories).FirstName);
        clock.Now = _now.AddSeconds(293);
        Assert.Empty((await feed.ReadAsync(_db, _teacher, default)).Stories);
    }

    [Fact]
    public async Task News_never_uses_an_email_as_a_name_and_merges_new_receipts_without_replays()
    {
        var clock = new NewsClock(_now);
        var feed = new AchievementFeed(clock);
        _peerMember.DisplayName = "test@example.com";
        _db.AccountBadges.Add(new AccountBadge { UserSub = _peer, Status = "earned", BadgeId = "wordle-win", Rank = 1, UpdatedUtc = _now.UtcDateTime });
        await _db.SaveChangesAsync();
        Assert.Equal("En elev", Assert.Single((await feed.ReadAsync(_db, _student, default)).Stories).FirstName);
        clock.Now = _now.AddSeconds(16);
        _db.QuestGoldAwards.Add(new QuestGoldAward { UserSub = _peer, QuestId = Guid.NewGuid(), Gold = 10, AwardedAtUtc = clock.Now });
        await _db.SaveChangesAsync();
        var stories = (await feed.ReadAsync(_db, _student, default)).Stories;
        Assert.Equal(2, stories.Length);
        Assert.Null(stories[0].BadgeId);
        Assert.Equal("wordle-win", stories[1].BadgeId);
    }
}
