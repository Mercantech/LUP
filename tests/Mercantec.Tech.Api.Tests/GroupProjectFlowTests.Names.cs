using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GroupProjectFlowTests
{
    [Fact]
    public async Task Unnamed_solo_group_is_named_once_and_replays_survive_a_rename()
    {
        var key = Guid.NewGuid();
        var api = As(new GroupsController(db, new(db)), teacher);
        var request = new SaveLearningGroup(hold, null, [noorId], RequestId: key, Repository: new(null, 0));
        var solo = Value<LearningGroupView>(await api.Create(request, default));
        Assert.Equal(ProjectNames.Group(key), solo.Name);
        var project = await db.GroupProjects.AsNoTracking().SingleAsync(p => p.Id == solo.Id);
        Assert.Equal(solo.Name, project.Title);
        Assert.True(project.AutomaticGit);
        Assert.Single(await db.Notebooks.Where(n => n.ProjectId == solo.Id).ToArrayAsync());
        db.ChangeTracker.Clear();

        var replay = Value<NotionGroupView>(await Groups().Create(hold, new("  ", [noorId], RequestId: key, Repository: new(null, 0)), default));
        Assert.Equal(solo.Id, replay.Id);
        Assert.Equal(solo.Name, replay.Name);
        Assert.IsType<BadRequestObjectResult>(await Groups().Update(hold, solo.Id, new(null, [noorId], solo.Version), default));
        Assert.IsType<BadRequestObjectResult>(await api.Update(solo.Id, request with { Name = " ", Version = solo.Version }, default));
        var renamed = Value<LearningGroupView>(await api.Update(solo.Id, request with { Name = "Atlas", Version = solo.Version }, default));
        Assert.Equal("Atlas", renamed.Name);
        db.ChangeTracker.Clear();
        var again = Value<LearningGroupView>(await api.Create(request, default));
        Assert.Equal("Atlas", again.Name);
        Assert.Equal("Atlas", (await db.GroupProjects.AsNoTracking().SingleAsync(p => p.Id == solo.Id)).Title);
        Assert.Equal(solo.Id, again.Id);
        Assert.IsType<ConflictObjectResult>(await api.Create(request with { Name = "Andet navn" }, default));
        Assert.Single(await db.GroupProjects.ToArrayAsync());
    }

    [Fact]
    public async Task Group_rename_respects_the_pattern_and_preserves_a_custom_project_title()
    {
        db.ProjectHoldSettings.Add(new() { HoldId = hold, TitlePattern = "Projekt · {gruppe}", AllowEmpty = true, TeacherSub = teacher });
        await db.SaveChangesAsync();
        var group = await Create("Første", aliId);
        var renamed = Value<NotionGroupView>(await Groups().Update(hold, group.Id, new("Andet", [aliId], group.Version), default));
        db.ChangeTracker.Clear();
        var project = await db.GroupProjects.AsNoTracking().SingleAsync(p => p.Id == group.Id);
        Assert.Equal("Projekt · Andet", project.Title);
        Assert.Equal(1, project.Version);
        Assert.IsType<NoContentResult>(await Projects(ali).Edit(group.Id, new("Egen titel", "", project.Version), default));
        db.ChangeTracker.Clear();
        Value<NotionGroupView>(await Groups().Update(hold, group.Id, new("Tredje", [aliId], renamed.Version), default));
        var after = await db.GroupProjects.AsNoTracking().SingleAsync(p => p.Id == group.Id);
        Assert.Equal("Egen titel", after.Title);
        Assert.Equal(project.Version + 1, after.Version);
    }

    [Fact]
    public async Task Batch_reserves_explicit_and_previously_used_names_before_generating_the_rest()
    {
        var key = Guid.NewGuid();
        await Create(ProjectNames.Group(key), noorId);
        var chosen = ProjectNames.Group(key, 1).ToUpperInvariant();
        var batch = new SaveNotionGroupBatch(
            [new(null, [aliId]), new(" ", [majaId]), new(chosen, [noorId])], RequestId: key, Repository: new(null, 0));
        var groups = Value<NotionGroupView[]>(await Groups().CreateBatch(hold, batch, default));
        Assert.Equal([ProjectNames.Group(key, 2), ProjectNames.Group(key, 3), chosen], groups.Select(g => g.Name));
        db.ChangeTracker.Clear();
        var replay = Value<NotionGroupView[]>(await Groups().CreateBatch(hold, batch, default));
        Assert.Equal(groups.Select(g => (g.Id, g.Name)), replay.Select(g => (g.Id, g.Name)));
        Assert.Equal(4, await db.GroupProjects.CountAsync());
        Assert.Equal(4, await db.Notebooks.CountAsync(n => n.ProjectId != null));
    }
}

public sealed class ProjectNameTests
{
    [Fact]
    public void Seed_shuffles_a_full_set_without_duplicates_or_pupil_data()
    {
        var seed = Guid.Parse("9f31c4aa-b3ad-4378-a7e9-b027968cf3ca");
        var names = Enumerable.Range(0, 1024).Select(i => ProjectNames.Group(seed, i)).ToArray();
        Assert.Equal(1024, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(names, name => Assert.Matches(@"^\p{Lu}\p{Ll}+ \p{Ll}+$", name));
        Assert.Equal(names[1], ProjectNames.Suggest(seed, [" " + names[0].ToUpperInvariant() + " "]));
        Assert.Equal(names[0] + " 2", ProjectNames.Suggest(seed, names));
        Assert.Throws<ArgumentOutOfRangeException>(() => ProjectNames.Group(seed, -1));
    }

    [Theory]
    [InlineData("Programmering", "Raske oddere", "programmering-raske-oddere")]
    [InlineData("C# / .NET", "Blå Ørne", "csharp-net-blaa-oerne")]
    [InlineData("C++ & Café", "Ægte løver", "cplusplus-cafe-aegte-loever")]
    [InlineData("F# i A\u030Arhus", "Bølger", "fsharp-i-aarhus-boelger")]
    [InlineData("../", "🎮", "projekt-gruppe")]
    public void Repository_combines_subject_and_group_with_a_stable_project_suffix(string subject, string group, string expected)
    {
        var id = Guid.Parse("9f31c4aa-b3ad-4378-a7e9-b027968cf3ca");
        Assert.Equal(expected, ProjectNames.RepositoryPrefix(subject, group));
        Assert.Equal(expected + "-9f31c4aa", ProjectNames.Repository(subject, group, id));
    }

    [Fact]
    public void Long_subjects_and_groups_leave_space_for_both_names_and_the_suffix()
    {
        var value = ProjectNames.Repository(new string('a', 250), new string('b', 120), Guid.NewGuid());
        Assert.Equal(100, value.Length);
        Assert.Matches("^[a]+-[b]+-[0-9a-f]{8}$", value);
    }
}
