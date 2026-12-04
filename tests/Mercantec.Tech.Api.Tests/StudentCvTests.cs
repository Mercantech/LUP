using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class ActionCenterTests
{
    private StudentCvController Cv(Guid? sub) => new(_db, TimeProvider.System) { ControllerContext = Api(sub).ControllerContext };

    [Fact]
    public async Task Cv_uses_earned_levels_game_milestones_and_the_students_recorded_work()
    {
        var group = Group(_member, _peerMember);
        var project = Quest("Spilmekanik");
        project.GameDesignSlot = 1;
        var submission = Submission(project, "submitted", [_member, _peerMember], group);
        Revision(submission, 2, [_peerMember], _now);
        Submission(Quest("Kun min makker"), "submitted", [_peerMember]);
        Submission(Quest("Kladde"), "draft", []);
        var higher = new AccountBadge { UserSub = _student, BadgeId = "playtest", Rank = 2, Status = "earned", Evidence = "Jeg gennemførte fem spiltests." };
        _db.AccountBadges.AddRange(higher, new() { UserSub = _student, BadgeId = "playtest", Rank = 1, Status = "earned" },
            new() { UserSub = _student, BadgeId = "git", Rank = 1, Status = "pending" },
            new() { UserSub = _student, BadgeId = "sql", Rank = 1, Status = "declined" },
            new() { UserSub = _peer, BadgeId = "ui", Rank = 1, Status = "earned" });
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        for (var i = 1; i <= 100; i++)
        {
            var date = today.AddDays(-i);
            _db.WordlePuzzles.Add(new() { Date = date });
            _db.WordlePlays.Add(new() { Date = date, UserSub = _student, Status = WordleStatus.Won });
        }
        var publication = new KnowledgeCheckPublication { Id = Guid.NewGuid(), Version = new() {
            Id = Guid.NewGuid(), Title = "Versionsstyring", Quiz = new() { Id = Guid.NewGuid() } } };
        _db.KnowledgeCheckAttempts.AddRange(
            new() { Id = Guid.NewGuid(), Publication = publication, UserSub = _student, Status = "graded", SubmittedAtUtc = DateTime.UtcNow },
            new() { Id = Guid.NewGuid(), Publication = publication, UserSub = _student, Status = "graded", SubmittedAtUtc = DateTime.UtcNow.AddDays(-1) },
            new() { Id = Guid.NewGuid(), Publication = publication, UserSub = _peer });
        foreach (var owner in new[] { _student, _peer })
            _db.UploadedGames.Add(new() { Id = Guid.NewGuid(), OwnerSub = owner, RequestId = Guid.NewGuid(),
                Title = owner == _student ? "Mit spil" : "Andres spil", CreatedAtUtc = DateTime.UtcNow,
                FileAsset = new() { Id = Guid.NewGuid(), Key = Guid.NewGuid().ToString() } });
        await _db.SaveChangesAsync();

        Assert.IsType<UnauthorizedResult>(await Cv(null).Get(default));
        var cv = Assert.IsType<StudentCv>(Assert.IsType<OkObjectResult>(await Cv(_student).Get(default)).Value);
        Assert.Equal(3, cv.Work.Length);
        Assert.Contains(cv.Work, i => i.Title == "Versionsstyring" && i.Detail == "Gennemført videnstjek");
        Assert.Contains(cv.Work, i => i.Title == "Mit spil");
        Assert.Contains(cv.Work, i => i.Title == "Spilmekanik" && i.Detail == "Game Design · Gruppeaflevering");
        Assert.Equal(3, cv.Badges.Length);
        Assert.Contains(cv.Badges, b => b.Title == "Playtester · Niveau 2" && b.Evidence == higher.Evidence);
        Assert.Contains(cv.Badges, b => b.Id == "wordle-100-dage" && b.Detail.Contains("100 dage"));
    }

    [Fact]
    public async Task Cv_draft_is_private_and_detects_conflicting_saves()
    {
        var draft = new CvDraft("Ada", "ada@example.test", "Udvikler", "Praktik", ["badge-1"], new() { ["quest-2"] = "Designede brugerfladen." });
        var request = new SaveCv(_student, Guid.Empty, draft);
        Assert.IsType<ConflictResult>(await Cv(_peer).Save(request, default));
        Assert.IsType<OkObjectResult>(await Cv(_student).Save(request, default));
        Assert.IsType<ConflictResult>(await Cv(_student).Save(request, default));
        var cv = Assert.IsType<StudentCv>(Assert.IsType<OkObjectResult>(await Cv(_student).Get(default)).Value);
        Assert.Equal("Ada", cv.Draft.Name);
        Assert.Equal(draft.Excluded, cv.Draft.Excluded);
        Assert.Equal(draft.Contributions, cv.Draft.Contributions);
        Assert.IsType<OkObjectResult>(await Cv(_student).Save(request with { Version = cv.Version }, default));
        var other = Assert.IsType<StudentCv>(Assert.IsType<OkObjectResult>(await Cv(_peer).Get(default)).Value);
        Assert.Equal("", other.Draft.Contact);
        Assert.Equal(Guid.Empty, other.Version);
    }
}
