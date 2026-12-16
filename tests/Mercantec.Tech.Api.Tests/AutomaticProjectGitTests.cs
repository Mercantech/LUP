using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Integrations.Lectio;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GitHubClassroomWorkflowTests
{
    private int generatedCopies;

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task FromHoldGuideToPublicGithubRepository(bool managed, bool useTemplate)
    {
        if (managed) await db.ClassroomBindings.ExecuteDeleteAsync();
        var config = managed ? SchoolConnection() : null;
        using var remote = new HttpClient(new Handler(ServeGitHub)) { BaseAddress = new Uri("https://fixture.invalid/") };
        var client = new GitHubClassroomClient(remote, protection, config);
        var guide = new ForloebController(db, new LectioCollectorClient(remote, NullLogger<LectioCollectorClient>.Instance), github: client)
            { ControllerContext = As(teacher, config).ControllerContext };
        var options = Read<GuideOptions>(await guide.Options(default));
        Assert.Equal(managed, options.ManagedGit);
        var input = new ProjectHoldGuide
        {
            Name = "Hold 2", SubjectName = "Fysik og IT", CourseTitle = "Byg en sensor", GroupMode = "solo",
            AllowEmpty = !useTemplate, Templates = useTemplate ? "Mercantec-GHC/starter" : "",
            BindingId = managed ? null : Assert.Single(options.Organizations).Id,
            Pupils = [new GuidePupil { UserSub = alice, Name = "Elev" }]
        };
        var body = new ForloebController.CreateForloebRequest(input.Name, input.Description, Setup: input);
        Assert.IsType<CreatedAtActionResult>((await guide.Create(body, default)).Result);
        db.ChangeTracker.Clear();
        Assert.IsType<OkObjectResult>((await guide.Create(body, default)).Result);
        var group = await db.LearningGroups.SingleAsync();
        Assert.Equal(ProjectNames.Group(input.RequestId), group.Name);
        Assert.NotEqual(hold, group.HoldId);
        Assert.True((await db.ProjectGitPolicies.SingleAsync()).AutoProvision);
        await RunWorkerTwiceAsync(config);
        var repo = await db.ProjectRepositories.SingleAsync();
        Assert.Equal("ready", repo.Status);
        Assert.Equal("Mercantec-GHC/" + ProjectNames.Repository("Fysik og IT", group.Name, group.Id), repo.FullName);
        Assert.Equal(group.HoldId, (await db.ClassroomBindings.SingleAsync(b => b.Id == repo.BindingId)).HoldId);
        Assert.Equal(1, createCalls);
        Assert.Equal(useTemplate ? 1 : 0, generatedCopies);
        Assert.True(repo.IsPublic);
        Assert.False(Assert.Single(repoPrivacy).Value);
        Assert.True(Read<ProjectGitState>(await As(alice, config).ProjectGit(group.Id, default)).IsPublic);
    }

    private static IConfiguration SchoolConnection(string account = "9") =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ProjectGit:AccountId"] = account, ["ProjectGit:Token"] = "schoolFixtureToken",
            ["ProjectGit:Templates"] = "Mercantec-GHC/starter"
        }).Build();

    private async Task RunWorkerTwiceAsync(IConfiguration? config = null)
    {
        await using var container = WorkerServices(config);
        using var worker = new ProjectGitWorker(container.GetRequiredService<IServiceScopeFactory>(), NullLogger<ProjectGitWorker>.Instance);
        await worker.RunOnceAsync(default);
        await worker.RunOnceAsync(default);
        db.ChangeTracker.Clear();
    }

    // With an isolated PostgreSQL server, exercise real row locks and the production worker query.
    [Fact]
    public async Task MultipleProjectsShareOneHoldConnectionAndKeepSeparateReservations()
    {
        var config = SchoolConnection();
        var input = Environment.GetEnvironmentVariable("LUP_PROJECTS_TEST_POSTGRES");
        var pg = string.IsNullOrWhiteSpace(input) ? null : new NpgsqlConnectionStringBuilder(input)
        {
            Database = $"lup_projects_{Guid.NewGuid():N}", Pooling = false
        };
        if (pg != null) Assert.Contains(pg.Host, new[] { "localhost", "127.0.0.1", "::1" });
        await using var container = new ServiceCollection()
            .AddDbContext<AppDbContext>(o =>
            {
                if (pg == null) o.UseSqlite(connection);
                else o.UseNpgsql(pg.ConnectionString);
            })
            .AddScoped(_ => new GitHubClassroomClient(new HttpClient(new Handler(ServeGitHub))
                { BaseAddress = new Uri("https://fixture.invalid/") }, protection, config))
            .AddScoped<ProjectGitService>().BuildServiceProvider();
        await using var outer = container.CreateAsyncScope();
        var context = outer.ServiceProvider.GetRequiredService<AppDbContext>();
        var newHold = Guid.NewGuid();
        try
        {
            if (pg != null)
            {
                // Upgrade an old automatic payout, then verify it is never offered again.
                await context.Database.MigrateAsync("20261216101930_GroupRepositorySelection");
                var oldQuest = Guid.NewGuid();
                var paidAt = new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
                await context.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO quest_gold_awards ("QuestId", "UserSub", "FeedbackId", "Gold", "Xp", "AwardedAtUtc")
                    VALUES ({oldQuest}, {alice}, {Guid.NewGuid()}, 25, 125, {paidAt})
                    """);
                await context.Database.MigrateAsync();
                var oldAward = await context.QuestGoldAwards.SingleAsync(a => a.QuestId == oldQuest);
                Assert.Equal(paidAt, oldAward.ClaimedAtUtc);
                var oldApi = new QuestRewardsController(context) { ControllerContext = As(alice).ControllerContext };
                Assert.False(Read<QuestRewardClaimDto>(await oldApi.Claim(oldQuest, default)).Claimed);
            }
            context.Hold.Add(new Hold
            {
                Id = newHold, Name = "H4",
                Forloeb = new Forloeb { Id = Guid.NewGuid(), Name = "Databaser", CreatedBySub = teacher }
            });
            var groups = Enumerable.Range(1, 3).Select(i =>
                new LearningGroup { Id = Guid.NewGuid(), HoldId = newHold }).ToList();
            context.LearningGroups.AddRange(groups);
            await context.SaveChangesAsync();
            Assert.Equal(3, groups.Select(g => g.Name).Distinct().Count());
            async Task Reserve(Guid id)
            {
                await using var scope = container.CreateAsyncScope();
                var git = scope.ServiceProvider.GetRequiredService<ProjectGitService>();
                Assert.NotNull(await git.EnsureAsync(id, null, default));
            }
            if (pg == null)
            {
                await Reserve(groups[0].Id);
                await Reserve(groups[1].Id);
            }
            else await Task.WhenAll(Reserve(groups[0].Id), Reserve(groups[1].Id), Reserve(groups[0].Id));
            using var worker = new ProjectGitWorker(container.GetRequiredService<IServiceScopeFactory>(), NullLogger<ProjectGitWorker>.Instance);
            await worker.RunOnceAsync(default);
            await worker.RunOnceAsync(default);
            var expected = await context.ClassroomBindings.SingleAsync(b => b.HoldId == newHold);
            var repos = await context.ProjectRepositories.AsNoTracking().ToListAsync();
            Assert.Equal(3, createCalls);
            Assert.Equal(3, repos.Count);
            foreach (var group in groups)
            {
                var repo = Assert.Single(repos, r => r.ProjectId == group.Id);
                Assert.Equal(expected.Id, repo.BindingId);
                Assert.Equal("ready", repo.Status);
                Assert.Equal("Mercantec-GHC/" + ProjectNames.Repository("Databaser", group.Name, group.Id), repo.FullName);
            }

            // Exercise the real Npgsql catalog projections after migration and provisioning.
            var catalog = new ProjectCatalogController(context) { ControllerContext = As(teacher).ControllerContext };
            var publicCards = Read<ProjectCatalogItem[]>(await catalog.List(default, publicOnly: true));
            Assert.Equal(3, publicCards.Length);
            Assert.All(publicCards, card =>
            {
                Assert.Equal("Databaser", card.Subject);
                Assert.Null(card.Path);
                Assert.Null(card.HoldName);
            });
            var personal = Read<ProjectCatalogItem[]>(await catalog.List(default));
            Assert.Equal(3, personal.Length);
            Assert.All(personal, card => Assert.StartsWith("/projects/group/", card.Path));

            // Three groups share four rules. Two concurrent syncs of one commit must
            // result in one receipt and one reward per student, including on Postgres.
            Assert.Equal(4, await context.LearningQuests.CountAsync(q => q.HoldId == newHold && q.ProjectRequirement != null));
            var teamId = groups[0].Id;
            var students = new[] { Guid.NewGuid(), Guid.NewGuid() };
            foreach (var account in students)
                context.LearningGroupMembers.Add(new()
                {
                    GroupId = teamId, Membership = new Membership
                        { Id = Guid.NewGuid(), HoldId = newHold, UserSub = account, DisplayName = "Elev" }
                });
            await context.SaveChangesAsync();
            var sha = new string('b', 40);
            var text = ProjectWords(100);
            await context.ProjectRepositories.Where(r => r.ProjectId == teamId)
                .ExecuteUpdateAsync(set => set.SetProperty(r => r.ReadmeStatus, "synced")
                    .SetProperty(r => r.ReadmeText, text).SetProperty(r => r.ReadmeSha, sha));
            async Task Redeem()
            {
                await using var scope = container.CreateAsyncScope();
                await ProjectQuestAwards.ReadmeAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(),
                    teamId, null, sha, default);
            }
            if (pg != null) await Task.WhenAll(Redeem(), Redeem());
            else { await Redeem(); await Redeem(); }
            Assert.Single(await context.SubmissionRevisions.Where(r => r.Submission.GroupId == teamId).ToArrayAsync());
            Assert.Equal(2, await context.QuestGoldAwards.CountAsync(a => students.Contains(a.UserSub)));
            Assert.Equal(2, await context.AccountBadges.CountAsync(b => students.Contains(b.UserSub) && b.BadgeId == "first-submission"));
            Assert.False(await context.AccountBadges.AnyAsync(b => b.UserSub == Guid.Empty));

            // The same student may click in two tabs. Only one request pays
            // their wallet. The other group member still has their own claim.
            var writer = students[0];
            var readme = await context.LearningQuests.SingleAsync(q => q.HoldId == newHold && q.ProjectRequirement == "readme");
            async Task<QuestRewardClaimDto> ClaimReadme()
            {
                await using var scope = container.CreateAsyncScope();
                var api = new QuestRewardsController(scope.ServiceProvider.GetRequiredService<AppDbContext>())
                    { ControllerContext = As(writer).ControllerContext };
                return Read<QuestRewardClaimDto>(await api.Claim(readme.Id, default));
            }
            var claims = pg != null ? await Task.WhenAll(ClaimReadme(), ClaimReadme())
                : new[] { await ClaimReadme(), await ClaimReadme() };
            Assert.Single(claims, c => c.Claimed);
            Assert.All(claims, c =>
            {
                Assert.Equal(AvatarEconomy.InitialGold + readme.RewardGold, c.Overview.Gold);
                Assert.Equal(readme.RewardXp, c.Overview.Xp);
                Assert.Empty(c.Overview.Pending);
            });
            Assert.Equal(students[1], (await context.QuestGoldAwards.SingleAsync(a =>
                a.QuestId == readme.Id && a.ClaimedAtUtc == null)).UserSub);

            // The logbook entry and its personal receipt share one transaction.
            var member = await context.Memberships.SingleAsync(m => m.UserSub == writer);
            var today = Mercantec.Tech.Api.Notebooks.NotebookPeriods.LocalDay(DateTimeOffset.UtcNow);
            async Task<ProjectLogbook> SaveLog()
            {
                await using var scope = container.CreateAsyncScope();
                var logs = new ProjectLogbookController(scope.ServiceProvider.GetRequiredService<AppDbContext>())
                    { ControllerContext = As(writer).ControllerContext };
                return Read<ProjectLogbook>(await logs.Save(teamId, new(member.Id, today, "Jeg har oprettet en database.", 0), default));
            }
            var logs = pg != null ? await Task.WhenAll(SaveLog(), SaveLog()) : new[] { await SaveLog(), await SaveLog() };
            Assert.All(logs, b => Assert.True(b.CompletedToday));
            Assert.Single(logs, b => b.AwardedNow);
            Assert.Single(await context.ProjectLogEntries.ToListAsync());
            var daily = await context.LearningQuests.SingleAsync(q => q.LogbookProjectId == teamId);
            Assert.Equal(writer, (await context.QuestGoldAwards.SingleAsync(a => a.QuestId == daily.Id)).UserSub);
        }
        finally
        {
            if (pg != null) await context.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task NewSoloProjectGetsOnePublicRepositoryWithoutAnExplicitPolicy()
    {
        var course = new TeachingCourse { HoldId = hold, Id = Guid.NewGuid(), Title = "C# og Øvelser" };
        db.TeachingCourses.Add(course);
        await db.SaveChangesAsync();
        var id = await SoloAsync();
        var name = $"csharp-og-oevelser-solo-{id.ToString("N")[..8]}";
        var before = Read<ProjectGitState>(await As(alice).ProjectGit(id, default));
        Assert.Equal("pending", before.Status);
        Assert.True(before.IsPublic);
        Assert.Equal($"Mercantec-GHC/{name}", before.SuggestedFullName);
        await RunWorkerTwiceAsync();
        var repo = await db.ProjectRepositories.SingleAsync();
        Assert.Equal("ready", repo.Status);
        Assert.Equal(name, repo.ProvisionName);
        Assert.True(repo.IsPublic);
        Assert.False(Assert.Single(repoPrivacy).Value);
        Assert.Equal(before.SuggestedFullName, repo.FullName);
        Assert.Equal(binding, repo.BindingId);
        Assert.Equal(1, createCalls);
        Assert.True(Read<ProjectGitState>(await As(alice).ProjectGit(id, default)).CanRenameRepository);
        Assert.True(Read<ProjectGitState>(await As(teacher).ProjectGit(id, default)).CanRenameRepository);
        Assert.IsType<NotFoundResult>(await As(bob).ProjectGit(id, default));
    }

    [Fact]
    public async Task OneCurriculumSubjectTakesPrecedenceButMultipleSubjectsRequireAnExplicitChoice()
    {
        db.HoldLearningGoals.AddRange(
            new HoldLearningGoal { HoldId = hold, SubjectCode = "A", SubjectName = "Programmering", Number = 1 },
            new HoldLearningGoal { HoldId = hold, SubjectCode = "A", SubjectName = "Programmering", Number = 2 });
        await db.SaveChangesAsync();
        var id = await SoloAsync();
        var single = Read<ProjectGitState>(await As(alice).ProjectGit(id, default));
        Assert.StartsWith("Mercantec-GHC/programmering-solo-", single.SuggestedFullName);
        db.HoldLearningGoals.Add(new HoldLearningGoal { HoldId = hold, SubjectCode = "B", SubjectName = "Web", Number = 1 });
        await db.SaveChangesAsync();
        var multiple = Read<ProjectGitState>(await As(alice).ProjectGit(id, default));
        Assert.StartsWith("Mercantec-GHC/h3-solo-", multiple.SuggestedFullName);
        await As(teacher).SetProjectPolicy(hold, new(binding, true, [], SubjectName: "Web"), default);
        await RunWorkerTwiceAsync();
        Assert.StartsWith("Mercantec-GHC/web-solo-", (await db.ProjectRepositories.SingleAsync()).FullName);
    }

    [Fact]
    public async Task ReservationKeepsSubjectAndGroupIfBothAreEditedBeforeTheRetry()
    {
        var id = await SoloAsync();
        var policy = Read<SaveProjectGitPolicy>(await As(teacher).SetProjectPolicy(hold,
            new(binding, true, [], SubjectName: "  Programmering C++ "), default));
        Assert.Equal("Programmering C++", policy.SubjectName);
        await using (var container = WorkerServices())
        {
            await using var scope = container.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<ProjectGitService>();
            var reservation = await service.EnsureAsync(id, null, default);
            Assert.Equal(ProjectNames.Repository("Programmering C++", "Solo", id), reservation?.ProvisionName);
        }
        await db.LearningGroups.ExecuteUpdateAsync(s => s.SetProperty(g => g.Name, "Nyt navn"));
        await As(teacher).SetProjectPolicy(hold, policy with { SubjectName = "Databaser" }, default);
        await RunWorkerTwiceAsync();
        Assert.Equal(ProjectNames.Repository("Programmering C++", "Solo", id), Assert.Single(createdRepos).Value);
    }

    [Fact]
    public async Task ManagedConnectionCreatesPublicRepoWithoutStoringOrExposingItsSecret()
    {
        await db.ClassroomBindings.ExecuteDeleteAsync();
        var id = await SoloAsync();
        var config = SchoolConnection();
        Assert.Equal("setup", Read<ProjectGitState>(await As(alice).ProjectGit(id, default)).Status);
        await RunWorkerTwiceAsync();
        Assert.Equal(0, createCalls);
        await RunWorkerTwiceAsync(config);
        var managed = await db.ClassroomBindings.SingleAsync();
        Assert.Equal(Guid.Empty, managed.TeacherSub);
        Assert.Empty(managed.ProtectedToken);
        Assert.Equal(ProjectGitDefaults.OrganizationId, managed.OrganizationId);
        Assert.Empty(Read<GitHubClassroomOrganization[]>(await As(teacher, config).Organizations(hold, default)));
        Assert.Equal(1, createCalls);
        Assert.Equal("Mercantec-GHC/" + ProjectNames.Repository("H3", "Solo", id),
            (await db.ProjectRepositories.SingleAsync()).FullName);
        var options = Read<SaveProjectGitPolicy>(await As(teacher, config).ProjectPolicy(hold, default));
        Assert.True(options.ManagedGit);
        Assert.Equal("Mercantec-GHC/starter", Assert.Single(options.ManagedTemplates!));
        await Assert.ThrowsAsync<ClassroomGitHubException>(() => As(teacher, config).SetProjectPolicy(hold,
            new(Guid.Empty, false, ["Mercantec-GHC/private"]), default));
        var saved = Read<SaveProjectGitPolicy>(await As(teacher, config).SetProjectPolicy(hold,
            new(Guid.Empty, false, ["Mercantec-GHC/starter"]), default));
        Assert.Equal(Guid.Empty, saved.BindingId);
        Assert.Single(await db.ClassroomBindings.ToArrayAsync());
    }

    [Fact]
    public async Task ManagedAccountMustMatchVerifiedMembership()
    {
        await db.ClassroomBindings.ExecuteDeleteAsync();
        await SoloAsync();
        await RunWorkerTwiceAsync(SchoolConnection("10"));
        Assert.Equal(0, createCalls);
        Assert.Equal("access", (await db.ProjectRepositories.SingleAsync()).Status);
    }

    [Theory]
    [InlineData("Mercantec-GHC", 14)]
    [InlineData("other", 147827278)]
    public async Task ForeignOrganizationCannotBecomeTheProjectDestination(string login, long orgId)
    {
        var id = await SoloAsync();
        await db.ClassroomBindings.ExecuteUpdateAsync(s => s.SetProperty(b => b.Login, login).SetProperty(b => b.OrganizationId, orgId));
        await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            As(teacher).SetProjectPolicy(hold, new(binding, true, []), default));
        await RunWorkerTwiceAsync();
        Assert.Equal("setup", Read<ProjectGitState>(await As(alice).ProjectGit(id, default)).Status);
        Assert.Empty(await db.ProjectRepositories.ToArrayAsync());
        Assert.Equal(0, createCalls);
    }

    [Fact]
    public async Task NoImplicitUseOfOtherTeachersCredentialsOrLegacyProjects()
    {
        var id = await SoloAsync();
        await db.ClassroomBindings.ExecuteUpdateAsync(s => s.SetProperty(b => b.TeacherSub, bob));
        await RunWorkerTwiceAsync();
        Assert.Equal("setup", Read<ProjectGitState>(await As(alice).ProjectGit(id, default)).Status);
        await db.GroupProjects.ExecuteUpdateAsync(s => s.SetProperty(p => p.AutomaticGit, false));
        await RunWorkerTwiceAsync(SchoolConnection());
        Assert.Empty(await db.ProjectRepositories.ToArrayAsync());
        Assert.Equal(0, createCalls);
    }

    [Fact]
    public async Task DeferredTemplatesNeverFallBackToAnEmptyRepository()
    {
        var id = await SoloAsync();
        db.ProjectHoldSettings.Add(new()
        {
            HoldId = hold, TeacherSub = teacher, RequestId = Guid.NewGuid(), AllowEmpty = true, Templates = "Mercantec-GHC/starter"
        });
        await db.SaveChangesAsync();
        await RunWorkerTwiceAsync(SchoolConnection());
        Assert.Empty(await db.ProjectRepositories.ToArrayAsync());
        await Assert.ThrowsAsync<ClassroomGitHubException>(() => As(alice).SyncProjectGit(id, null, default));
        Assert.Equal(0, createCalls);
    }
}
