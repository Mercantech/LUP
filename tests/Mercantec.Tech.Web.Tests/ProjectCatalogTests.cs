using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class ProjectCatalogTests
{
    private static ProjectCatalogItem Item(string title, int day, bool video = false) => new(
        "group", title, "Et byggesæt", "Blå oddere", "Programmering", "H3",
        $"/projects/group/{Guid.NewGuid():D}", $"https://github.com/Mercantec-GHC/projekt-{day}",
        true, new DateTimeOffset(2026, 12, day, 0, 0, 0, TimeSpan.Zero), HasVideo: video);

    [Fact]
    public async Task Search_composes_with_filters_and_restores_a_link_without_reloading_the_data()
    {
        var api = new CatalogApi(Item("Ålborg", 9, video: true), Item("Æbler", 10), Item("Ø", 8));
        await using var ctx = await LearningUiTestContext.CreateAsync(api);
        var nav = ctx.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/projects?type=group&hold=H3&fag=Programmering&sort=az");
        var page = ctx.Render<ProjectCatalog>();
        string[] Titles() => page.FindAll(".catalog-open").Select(x => x.TextContent.Trim()).ToArray();

        page.WaitForAssertion(() => Assert.Equal(["Æbler", "Ø", "Ålborg"], Titles()));
        page.Find("#project-sort").Change("za");
        page.WaitForAssertion(() => Assert.Equal(["Ålborg", "Ø", "Æbler"], Titles()));
        page.Find("#project-sort").Change("old");
        page.WaitForAssertion(() => Assert.Equal(["Ø", "Ålborg", "Æbler"], Titles()));
        page.Find("#project-sort").Change("new");
        page.WaitForAssertion(() => Assert.Equal(["Æbler", "Ålborg", "Ø"], Titles()));
        page.Find("#project-search").Input("ODDERE byggesaet blaa");
        page.Find("#project-scope").Change("video");
        page.WaitForAssertion(() => Assert.Equal(["Ålborg"], Titles()));
        Assert.Contains("vis=video", nav.Uri);
        Assert.Contains("hold=H3", nav.Uri);
        Assert.Contains("fag=Programmering", nav.Uri);
        page.Find("#project-search").Input("mangler");
        page.WaitForAssertion(() => Assert.Empty(Titles()));
        page.Find(".project-clear").Click();
        page.WaitForAssertion(() => Assert.Equal(6, Titles().Length));
        page.Find("#project-search").Input("Arduino");
        page.WaitForAssertion(() => Assert.Equal(["Sensorstation"], Titles()));
        Assert.Single(api.Requests);
    }

    [Fact]
    public async Task Group_art_uses_the_group_even_with_a_custom_title_and_matches_the_public_slug()
    {
        var api = new CatalogApi(
            Item("Spil", 9) with { GroupName = "Modige ugler" },
            Item("spil-modige-ugler-0123abcd", 8) with { GroupName = null, Path = null },
            Item("Modige ugler", 7) with { GroupName = "Eget navn" });
        await using var ctx = await LearningUiTestContext.CreateAsync(api);
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo("/projects?type=group");
        var page = ctx.Render<ProjectCatalog>();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".project-art").Count));
        Assert.All(page.FindAll(".project-art"), art => Assert.Equal(
            ["/images/project-covers/scene-02.webp", "/images/project-covers/mascot-02.webp"],
            art.QuerySelectorAll("img").Select(x => x.GetAttribute("src")!).ToArray()));
        Assert.Single(page.FindAll(".catalog-art"));
    }

    [Fact]
    public async Task Paging_clamps_bad_links_and_new_search_starts_on_page_one()
    {
        var api = new CatalogApi(Enumerable.Range(1, 25).Select(n => Item($"Titel {n}", n)).ToArray());
        await using var ctx = await LearningUiTestContext.CreateAsync(api);
        var nav = ctx.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/projects?side=999&type=group");
        var page = ctx.Render<ProjectCatalog>();
        page.WaitForAssertion(() => Assert.Contains("Side 3 af 3", page.Markup));
        Assert.Single(page.FindAll(".project-entry"));
        Assert.True(page.Find(".project-next").HasAttribute("disabled"));
        page.Find("#project-search").Input("Titel");
        page.WaitForAssertion(() => Assert.Contains("Side 1 af 3", page.Markup));
        Assert.Equal(12, page.FindAll(".project-entry").Count);
        page.Find(".project-next").Click();
        page.WaitForAssertion(() => Assert.Contains("Side 2 af 3", page.Markup));
        Assert.Single(api.Requests);
    }

    [Fact]
    public async Task Teacher_preview_and_logout_remove_private_entries_and_request_only_public_data()
    {
        var api = new CatalogApi(Item("Lukket klasse", 8) with { IsPublic = false, RepositoryUrl = null });
        await using var ctx = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = ctx.Render<ProjectCatalog>();
        page.WaitForAssertion(() => Assert.Contains("Lukket klasse", page.Markup));
        Assert.Equal(LearningUiTestContext.AccountId.ToString(), api.Requests[0].Subject);
        await page.InvokeAsync(() => ctx.ViewAs.EnterCourse("/courses"));
        page.WaitForAssertion(() => Assert.DoesNotContain("Lukket klasse", page.Markup));
        Assert.Empty(page.FindAll("#project-hold"));
        Assert.Empty(page.FindAll("a[href='/projects/mine']"));
        Assert.Single(page.FindAll("a[href='/projects/deployments']"));
        await page.InvokeAsync(ctx.ViewAs.Exit);
        page.WaitForAssertion(() => Assert.Contains("Lukket klasse", page.Markup));
        await page.InvokeAsync(ctx.Auth.LogoutLocalAsync);
        page.WaitForAssertion(() => Assert.DoesNotContain("Lukket klasse", page.Markup));
        Assert.Empty(page.FindAll("a[href='/projects/deployments']"));
        var nav = ctx.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/projects?type=design&hold=H3&vis=mine");
        page.WaitForAssertion(() => Assert.Equal(3, page.FindAll(".project-entry").Count));
        Assert.Empty(page.FindAll(".project-clear"));
        Assert.Equal([false, true, false, true], api.Requests.Select(x => x.PublicOnly).ToArray());
        Assert.All(api.Requests.Where(x => x.PublicOnly), x => Assert.Null(x.Subject));
    }

    [Fact]
    public async Task Failure_keeps_examples_and_retry_restores_live_projects()
    {
        var api = new CatalogApi(Item("Projekt fra API", 8)) { Fail = true };
        await using var ctx = await LearningUiTestContext.CreateAsync(api);
        var page = ctx.Render<ProjectCatalog>();
        page.WaitForElement(".catalog-error");
        Assert.Equal(3, page.FindAll(".project-entry").Count);
        api.Fail = false;
        page.Find(".catalog-error button").Click();
        page.WaitForAssertion(() => Assert.Contains("Projekt fra API", page.Markup));
        Assert.Empty(page.FindAll(".catalog-error"));
    }

    private sealed class CatalogApi(params ProjectCatalogItem[] items) : HttpMessageHandler
    {
        public readonly List<(bool PublicOnly, string? Subject)> Requests = [];
        public bool Fail { get; set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("/api/projects/catalog", request.RequestUri!.AbsolutePath);
            var publicOnly = request.RequestUri.Query == "?publicOnly=true";
            Requests.Add((publicOnly, request.Headers.TryGetValues(ProfileNameRules.SubjectHeader, out var values) ? values.Single() : null));
            return Task.FromResult(new HttpResponseMessage(Fail ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK)
            {
                Content = JsonContent.Create(publicOnly ? Array.Empty<ProjectCatalogItem>() : items)
            });
        }
    }
}
