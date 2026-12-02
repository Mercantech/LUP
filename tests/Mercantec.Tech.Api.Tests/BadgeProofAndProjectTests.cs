using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class ActionCenterTests
{
    [Fact]
    public async Task Badge_proof_is_opt_in_owner_scoped_and_revocable()
    {
        BadgeProofsController Proofs(Guid? sub) => new(_db) { ControllerContext = Api(sub).ControllerContext };
        var award = new AccountBadge { UserSub = _student, BadgeId = "playtest", Rank = 2, Status = "earned",
            UpdatedUtc = new DateTime(2026, 11, 20, 14, 0, 0, DateTimeKind.Utc), ReviewerSub = _teacher, Evidence = "Jeg afprøvede <script>." };
        var pending = new AccountBadge { UserSub = _student, BadgeId = "git", Rank = 1 };
        _db.AccountBadges.AddRange(award, pending);
        await _db.SaveChangesAsync();
        var owner = Proofs(_student);
        var publicPage = Proofs(null);
        Assert.IsType<NotFoundResult>(await publicPage.Proof(award.Id, default));
        Assert.IsType<NotFoundResult>(await owner.Publish(pending.Id, default));
        Assert.IsType<NotFoundResult>(await Proofs(_peer).Publish(award.Id, default));
        async Task<Guid> Share() => Assert.IsType<Guid>(Assert.IsType<OkObjectResult>(await owner.Publish(award.Id, default)).Value);
        var token = await Share();
        Assert.Equal(token, await Share());
        var page = Assert.IsType<ContentResult>(await publicPage.Proof(token, default)).Content!;
        Assert.Contains("Playtester", page); Assert.Contains("20. november 2026", page);
        Assert.Contains("&lt;script&gt;", page); Assert.DoesNotContain(_student.ToString(), page);
        Assert.IsType<NotFoundResult>(await Proofs(_peer).Unpublish(award.Id, default));
        Assert.IsType<NoContentResult>(await owner.Unpublish(award.Id, default));
        Assert.IsType<NotFoundResult>(await publicPage.Proof(token, default));
        Assert.NotEqual(token, await Share());
    }

    [Fact]
    public async Task Game_design_project_links_three_local_quests_and_only_discloses_own_revisions()
    {
        GameDesignProjectsController Projects(Guid sub, bool teacher = false) => new(_db, new CourseAccess(_db))
            { ControllerContext = Api(sub, teacher).ControllerContext };
        var pitch = Quest("Pitch"); var prototype = Quest("Prototype"); var playtest = Quest("Playtest");
        var targeted = Quest("Kun udvalgte", audience: "students"); var outside = Quest("Andet hold", _otherHold);
        var group = Submission(prototype, "submitted", [_member, _peerMember], Group(_member, _peerMember));
        Revision(group, 2, [_peerMember], _now);
        await _db.SaveChangesAsync();
        var own = Projects(_student); var teacher = Projects(_teacher, true);
        var initial = new SaveProjectQuests([], [pitch.Id, prototype.Id, playtest.Id]);
        Assert.IsType<NotFoundResult>(await own.Save(_hold.Id, initial, default));
        Assert.IsType<NotFoundResult>(await Projects(_otherTeacher, true).Save(_hold.Id, initial, default));
        Assert.IsType<BadRequestResult>(await teacher.Save(_hold.Id, new([], [pitch.Id, prototype.Id, outside.Id]), default));
        Assert.IsType<BadRequestResult>(await teacher.Save(_hold.Id, new([], [pitch.Id, pitch.Id, playtest.Id]), default));
        Assert.IsType<NoContentResult>(await teacher.Save(_hold.Id, initial, default));
        Assert.IsType<NoContentResult>(await teacher.Save(_hold.Id, initial, default));
        var project = Assert.IsType<GameDesignProject>(Assert.IsType<OkObjectResult>(await own.Detail(_hold.Id, default)).Value);
        Assert.Equal(initial.Selected, project.Quests.Select(q => q.Id));
        Assert.Empty(project.Options);
        Assert.Empty(project.Quests[0].Receipts);
        var receipt = Assert.Single(project.Quests[1].Receipts);
        Assert.Equal(group.Id, receipt.SubmissionId); Assert.Equal(1, receipt.Revision);
        var changed = new[] { targeted.Id, prototype.Id, pitch.Id };
        Assert.IsType<ConflictResult>(await teacher.Save(_hold.Id, new([], changed), default));
        Assert.IsType<NoContentResult>(await teacher.Save(_hold.Id, new(initial.Selected, changed), default));
        project = Assert.IsType<GameDesignProject>(Assert.IsType<OkObjectResult>(await own.Detail(_hold.Id, default)).Value);
        Assert.Equal(new[] { prototype.Id, pitch.Id }, project.Quests.Select(q => q.Id));
        Assert.IsType<NotFoundResult>(await Projects(Guid.NewGuid()).Detail(_hold.Id, default));
    }
}
