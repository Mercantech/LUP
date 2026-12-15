using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GitHubClassroomWorkflowTests
{
    private ProjectCatalogController Catalog(Guid? caller = null) => new(db)
    {
        ControllerContext = caller is Guid account ? As(account).ControllerContext :
            new ControllerContext { HttpContext = new DefaultHttpContext() }
    };

    private async Task<ProjectCatalogItem[]> CatalogAsync(Guid? caller = null, bool publicOnly = false) =>
        Read<ProjectCatalogItem[]>(await Catalog(caller).List(default, publicOnly));

    private async Task<Guid> CatalogProjectAsync(long? repositoryId, bool isPublic = true)
    {
        var id = await SoloAsync();
        var project = await db.GroupProjects.SingleAsync(p => p.Id == id);
        project.Title = "Intern titel";
        project.CreatedAtUtc = new DateTimeOffset(2026, 12, 14, 1, 50, 0, TimeSpan.FromHours(2)).ToUniversalTime();
        project.Description = "Projektets private beskrivelse";
        if (repositoryId.HasValue)
        {
            var name = $"Mercantec-GHC/spil-ravne-{repositoryId}";
            db.ProjectRepositories.Add(new()
            {
                ProjectId = id, BindingId = binding, Status = "ready", RepositoryId = repositoryId,
                FullName = name, Url = $"https://github.com/{name}", IsPublic = isPublic,
                ReadmeText = "Intern README-kopi", ReadmeAuthor = "Elev 7"
            });
        }
        await db.SaveChangesAsync();
        return id;
    }

    private Guid CatalogMedia(Guid projectId, string kind, int version, string state = "ready")
    {
        var file = new FileAsset { Id = Guid.NewGuid(), OwnerSub = alice, HoldId = hold, Key = $"{projectId}/{kind}/{version}" };
        var upload = Guid.NewGuid();
        db.ProjectMediaReceipts.Add(new()
        {
            ProjectId = projectId, UploadId = upload, FileAssetId = file.Id, Kind = kind, State = state
        });
        db.ProjectMedia.Add(new()
        {
            Id = Guid.NewGuid(), ProjectId = projectId, UploadId = upload, FileAssetId = file.Id, FileAsset = file,
            Kind = kind, Version = version, Title = "Privat medietitel"
        });
        return file.Id;
    }

    [Fact]
    public async Task ProjectCatalog_guest_peers_and_teacher_preview_see_only_the_public_repository()
    {
        var shared = await CatalogProjectAsync(45);
        var restricted = await CatalogProjectAsync(46, isPublic: false);
        var noRepo = await CatalogProjectAsync(null);
        db.ProjectHoldSettings.Add(new() { HoldId = hold, TeacherSub = teacher, SubjectName = "Designfag" });
        var cover = CatalogMedia(shared, "image", 1);
        CatalogMedia(shared, "image", 2, "received");
        CatalogMedia(shared, "video", 1);
        await db.SaveChangesAsync();

        var expected = new ProjectCatalogItem("group", "spil-ravne-45", null, null, null, null, null,
            "https://github.com/Mercantec-GHC/spil-ravne-45", true, new DateTimeOffset(2026, 12, 13, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(expected, Assert.Single(await CatalogAsync()));
        Assert.Equal(expected, Assert.Single(await CatalogAsync(bob)));
        Assert.Equal(expected, Assert.Single(await CatalogAsync(teacher, publicOnly: true)));

        foreach (var account in new[] { alice, teacher })
        {
            var cards = await CatalogAsync(account);
            Assert.Equal(3, cards.Length);
            var own = Assert.Single(cards, p => p.Path == $"/projects/group/{shared:D}");
            Assert.Equal("Intern titel", own.Title);
            Assert.Equal("Projektets private beskrivelse", own.Description);
            Assert.Equal("Solo", own.GroupName);
            Assert.Equal("Designfag", own.Subject);
            Assert.Equal("H3", own.HoldName);
            Assert.NotNull(own.CreatedAtUtc);
            Assert.Equal(cover, own.CoverId);
            Assert.True(own.HasVideo);
            Assert.True(own.IsPublic);
            Assert.Equal(expected.RepositoryUrl, own.RepositoryUrl);
            var hidden = Assert.Single(cards, p => p.Path == $"/projects/group/{restricted:D}");
            Assert.Equal("https://github.com/Mercantec-GHC/spil-ravne-46", hidden.RepositoryUrl);
            Assert.False(hidden.IsPublic);
            var pending = Assert.Single(cards, p => p.Path == $"/projects/group/{noRepo:D}");
            Assert.Null(pending.RepositoryUrl);
            Assert.False(pending.IsPublic);
        }
        var stale = Catalog(alice);
        stale.Request.Headers[ProfileNameRules.SubjectHeader] = bob.ToString();
        Assert.IsType<ConflictObjectResult>(await stale.List(default));

        await db.LearningGroupMembers.ExecuteDeleteAsync();
        Assert.Equal(expected, Assert.Single(await CatalogAsync(alice)));
    }

    [Fact]
    public async Task ProjectCatalog_infers_subject_only_from_an_unchanged_generated_public_name()
    {
        var id = await CatalogProjectAsync(45);
        var name = ProjectNames.Repository("Web design", ProjectNames.Group(Guid.NewGuid(), 593), id);
        var fullName = $"{ProjectGitDefaults.Organization}/{name}";
        db.ProjectHoldSettings.Add(new() { HoldId = hold, TeacherSub = teacher, SubjectName = "Internt fag" });
        await db.SaveChangesAsync();
        await db.ProjectRepositories.ExecuteUpdateAsync(s => s.SetProperty(r => r.ProvisionName, name)
            .SetProperty(r => r.FullName, fullName).SetProperty(r => r.Url, $"https://github.com/{fullName}"));
        Assert.Equal("Web design", Assert.Single(await CatalogAsync()).Subject);
        Assert.Equal("Internt fag", Assert.Single(await CatalogAsync(alice)).Subject);

        await db.ProjectRepositories.ExecuteUpdateAsync(s => s.SetProperty(r => r.FullName, "Mercantec-GHC/arkaden")
            .SetProperty(r => r.Url, "https://github.com/Mercantec-GHC/arkaden"));
        Assert.Null(Assert.Single(await CatalogAsync()).Subject);
    }

    [Theory]
    [InlineData("Mercantec-GHC/spil", "https://github.com.example.org/Mercantec-GHC/spil")]
    [InlineData("Mercantec-GHC/spil", "https://github.com/Mercantec-GHC/andet")]
    [InlineData("Anden/spil", "https://github.com/Anden/spil")]
    [InlineData("Mercantec-GHC/../privat", "https://github.com/Mercantec-GHC/../privat")]
    [InlineData("Mercantec-GHC/spil?token=dummy", "https://github.com/Mercantec-GHC/spil?token=dummy")]
    public async Task ProjectCatalog_rejects_mismatched_names_and_untrusted_links(string fullName, string url)
    {
        await CatalogProjectAsync(45);
        await db.ProjectRepositories.ExecuteUpdateAsync(s => s.SetProperty(r => r.FullName, fullName).SetProperty(r => r.Url, url));
        Assert.Empty(await CatalogAsync());
        Assert.Null(Assert.Single(await CatalogAsync(alice)).RepositoryUrl);
    }

    [Fact]
    public async Task ProjectCatalog_requires_an_active_project_and_confirmed_repository_in_the_school_organization()
    {
        var id = await CatalogProjectAsync(45);
        await db.ClassroomBindings.ExecuteUpdateAsync(s => s.SetProperty(b => b.OrganizationId, 17L));
        Assert.Empty(await CatalogAsync());
        await db.ClassroomBindings.ExecuteUpdateAsync(s => s.SetProperty(b => b.OrganizationId, ProjectGitDefaults.OrganizationId));
        await db.ProjectRepositories.ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, "error"));
        Assert.Empty(await CatalogAsync());
        await db.ProjectRepositories.ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, "ready").SetProperty(r => r.RepositoryId, (long?)null));
        Assert.Empty(await CatalogAsync());
        await db.ProjectRepositories.ExecuteUpdateAsync(s => s.SetProperty(r => r.RepositoryId, 45L));
        Assert.Single(await CatalogAsync());
        await db.GroupProjects.Where(p => p.Id == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Archived, true));
        Assert.Empty(await CatalogAsync());
        Assert.Empty(await CatalogAsync(teacher));
    }

    [Fact]
    public async Task ProjectCatalog_obeys_design_quest_audience_and_private_game_ownership()
    {
        var aliceMembership = await db.Memberships.Where(m => m.UserSub == alice).Select(m => m.Id).SingleAsync();
        await db.LearningQuests.ExecuteUpdateAsync(s => s.SetProperty(q => q.GameDesignSlot, 1)
            .SetProperty(q => q.AudienceMode, "students"));
        db.QuestAudienceMemberships.Add(new() { QuestId = quest, MembershipId = aliceMembership });
        var own = Guid.NewGuid();
        foreach (var fileId in new[] { own, Guid.NewGuid() })
        {
            var file = new FileAsset { Id = fileId, Key = $"files/{fileId:N}/game.html", OwnerSub = fileId == own ? alice : bob };
            db.UploadedGames.Add(new()
            {
                Id = Guid.NewGuid(), OwnerSub = alice, FileAssetId = fileId, FileAsset = file,
                Title = "Labyrint", RequestId = Guid.NewGuid(), EntryPoint = "index.html", CreatedAtUtc = DateTime.UtcNow
            });
        }
        await db.SaveChangesAsync();
        Assert.Empty(await CatalogAsync());
        Assert.Empty(await CatalogAsync(bob));
        Assert.Empty(await CatalogAsync(alice, publicOnly: true));
        var cards = await CatalogAsync(alice);
        var game = Assert.Single(cards, c => c.Kind == "game");
        Assert.Equal($"/files/{own:D}", game.Path);
        Assert.False(game.IsPublic);
        Assert.Equal($"/projects/game-design/{hold:D}", Assert.Single(cards, c => c.Kind == "design").Path);
        Assert.Equal("design", Assert.Single(await CatalogAsync(teacher)).Kind);
        await db.LearningQuests.ExecuteUpdateAsync(s => s.SetProperty(q => q.Published, false));
        Assert.Equal("game", Assert.Single(await CatalogAsync(alice)).Kind);
        Assert.Equal("design", Assert.Single(await CatalogAsync(teacher)).Kind);
    }
}
