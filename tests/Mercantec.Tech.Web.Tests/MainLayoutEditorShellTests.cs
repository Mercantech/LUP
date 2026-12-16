using System.Net;
using System.Net.Http.Json;
using Bunit;
using Bunit.TestDoubles;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Avatars;
using Mercantec.Tech.Web.Components;
using Mercantec.Tech.Web.Demo;
using Mercantec.Tech.Web.Layout;
using Mercantec.Tech.Web.Navigation;
using Mercantec.Tech.Web.Notebooks;
using Mercantec.Tech.Web.Pages;
using Mercantec.Tech.Web.ProfileNames;
using Mercantec.Tech.Web.Students;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Tests;

public sealed class MainLayoutEditorShellTests
{
    [Theory]
    [InlineData("/games#lup-arcade", "arcade")]
    [InlineData("/games#lup-birthday", "birthday")]
    [InlineData("/games#lup-valentine", "valentine")]
    [InlineData("/games#lup-easter", "easter")]
    [InlineData("/games", null)]
    [InlineData("/games#other-section", null)]
    public async Task Only_known_activity_links_select_their_theme(string route, string? selected)
    {
        using var api = new LayoutApi();
        ThemeJavaScript? javascript = null;
        using var context = await CreateContext(api, configure: services =>
        {
            var inner = Assert.IsType<TestJavaScriptRuntime>(
                services.Last(service => service.ServiceType == typeof(IJSRuntime)).ImplementationInstance);
            javascript = new ThemeJavaScript(inner);
            services.AddSingleton<IJSRuntime>(javascript);
        });
        context.Services.GetRequiredService<NavigationManager>().NavigateTo(route);
        var layout = context.Render<MainLayout>();
        layout.WaitForAssertion(() => Assert.Equal(selected ?? "christmas",
            layout.FindComponent<Stub<ThemePicker>>().Instance.Parameters.Get(picker => picker.Value)));
        if (selected is null) Assert.Empty(javascript!.Selections);
        else Assert.Equal(selected, Assert.Single(javascript!.Selections));
    }

    [Theory]
    [InlineData("/notion/11111111-aaaa-4111-8111-111111111111", true, true)]
    [InlineData("/notion/11111111-aaaa-4111-8111-111111111111?published=true", true, true)]
    [InlineData("/NOTION/11111111-AAAA-4111-8111-111111111111", true, true)]
    [InlineData("/notion", true, false)]
    [InlineData("/notion/connections", true, false)]
    [InlineData("/notion/holds/11111111-aaaa-4111-8111-111111111111", true, false)]
    [InlineData("/notes/collections/11111111-aaaa-4111-8111-111111111111", true, true)]
    [InlineData("/notes/ml2027", true, true)]
    [InlineData("/notes/connections", true, false)]
    [InlineData("/notebook", true, true)]
    [InlineData("/notebook/11111111-aaaa-4111-8111-111111111111", true, true)]
    [InlineData("/journal", true, true)]
    [InlineData("/teacher/notebook-templates", true, true)]
    [InlineData("/teacher/notebook-templates/11111111-aaaa-4111-8111-111111111111", true, true)]
    [InlineData("/teacher/notebooks", true, false)]
    [InlineData("/library", true, false)]
    [InlineData("/notion/11111111-aaaa-4111-8111-111111111111", false, false)]
    public async Task Only_authenticated_document_routes_use_the_edge_to_edge_editor_shell(string route, bool authenticated, bool expected)
    {
        using var api = new LayoutApi();
        using var context = await CreateContext(api);
        if (!authenticated) await context.Auth.LogoutLocalAsync();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo(route);
        var layout = context.Render<MainLayout>(parameters => parameters.Add(x => x.Body, (RenderFragment)(builder => builder.AddContent(0, "Dokumentets indhold"))));

        Assert.Equal(expected, layout.Find(".lup").ClassList.Contains("notion-ide-shell"));
        Assert.Equal(!authenticated, layout.Find(".lup").ClassList.Contains("public-shell"));
        Assert.Contains("Dokumentets indhold", layout.Find("#main-content").TextContent);
    }

    [Fact]
    public async Task Leaving_a_document_restores_the_normal_shell_without_replacing_its_page_content()
    {
        using var api = new LayoutApi();
        using var context = await CreateContext(api);
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/notes/11111111-aaaa-4111-8111-111111111111");
        var layout = context.Render<MainLayout>(parameters => parameters.Add(x => x.Body, (RenderFragment)(builder => builder.AddContent(0, "Aktuelt indhold"))));
        Assert.Contains("notion-ide-shell", layout.Find(".lup").ClassList);

        navigation.NavigateTo("/notes/connections");
        layout.WaitForAssertion(() => Assert.DoesNotContain("notion-ide-shell", layout.Find(".lup").ClassList));
        Assert.Contains("Aktuelt indhold", layout.Find("#main-content").TextContent);
    }

    [Fact]
    public async Task Public_navigation_uses_the_home_logo_and_overview_on_desktop_and_mobile()
    {
        using var api = new LayoutApi();
        using var context = await CreateContext(api);
        await context.Auth.LogoutLocalAsync();
        var layout = context.Render<MainLayout>();

        Assert.Equal("/", layout.Find("a.brand").GetAttribute("href"));
        Assert.Equal("LUP – Lokal UndervisningsPlatform", layout.Find("a.brand").GetAttribute("aria-label"));
        Assert.Equal(2, layout.FindAll("header nav a[href='/library']").Count);
        Assert.Empty(layout.FindAll("a[href='/dagens-citat']"));
        Assert.All(layout.FindAll("header nav a[href='/library']"), link => Assert.Equal("Oversigt", link.TextContent));
        Assert.DoesNotContain(layout.FindAll("header nav a"), link => link.TextContent.Trim() == "Undervisning");
        Assert.Single(layout.FindComponents<Stub<ThemePicker>>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Members_can_find_the_daily_quote_and_pin_it_to_their_own_home(bool teacher)
    {
        using var api = new LayoutApi();
        using var context = await CreateContext(api, teacher);
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/dagens-citat");
        var layout = context.Render<MainLayout>();

        var link = Assert.Single(layout.FindAll(".lup-account [aria-label='Genveje'] a[href='/dagens-citat']"));
        Assert.Equal("Dagens citat", link.TextContent.Trim());
        Assert.Equal("page", link.GetAttribute("aria-current"));
        var href = Assert.IsType<string>(FavoriteShortcutNavigation.Destination(new Uri(navigation.Uri)));
        Assert.Equal("/dagens-citat", href);
        var shortcut = FavoriteShortcutNavigation.Describe(href, "", teacher);
        Assert.Equal("Dagens citat", shortcut.Title);
        Assert.True(FavoriteShortcutRules.IsValidList([shortcut]));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Projects_is_in_both_main_menus_and_stays_active_on_alias_and_descendants(bool signedIn, bool teacher)
    {
        using var api = new LayoutApi();
        using var context = await CreateContext(api, teacher);
        if (!signedIn) await context.Auth.LogoutLocalAsync();
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/projects?sort=recent#gallery");
        var layout = context.Render<MainLayout>();

        void AssertActive(string current)
        {
            foreach (var menu in new[] { ".mainnav", ".lup-mobile-menu" })
            {
                var link = Assert.Single(layout.FindAll($"header {menu} a[aria-current]"));
                Assert.Equal("/projects", link.GetAttribute("href"));
                Assert.Equal("Projekter", link.TextContent.Trim());
                Assert.Equal(current, link.GetAttribute("aria-current"));
                Assert.Contains("active", link.ClassList);
            }
        }

        AssertActive("page");
        Assert.Equal(signedIn, layout.FindAll(".lup-account a[href='/projects/mine']").Any());
        navigation.NavigateTo("/explore/projects/");
        layout.WaitForAssertion(() => AssertActive("page"));
        navigation.NavigateTo("/explore/projects/sensorstation");
        layout.WaitForAssertion(() => AssertActive("true"));
        if (signedIn)
        {
            navigation.NavigateTo("/projects/mine");
            layout.WaitForAssertion(() => AssertActive("true"));
            navigation.NavigateTo("/projects/group/11111111-aaaa-4111-8111-111111111111/git");
            layout.WaitForAssertion(() => AssertActive("true"));
        }
        navigation.NavigateTo("/library");
        layout.WaitForAssertion(() => Assert.Equal(2, layout.FindAll("header nav a[href='/library'][aria-current]").Count));
        Assert.Empty(layout.FindAll("header nav a[href='/projects'][aria-current]"));
    }

    [Fact]
    public void Project_catalog_favorites_use_one_destination_without_merging_personal_projects()
    {
        var old = new Uri("https://lup.invalid/explore/projects/?q=web#list");
        Assert.Equal("/projects", FavoriteShortcutNavigation.Destination(old));
        Assert.True(FavoriteShortcutNavigation.Matches("/explore/projects", "/projects"));
        Assert.False(FavoriteShortcutNavigation.Matches("/projects/mine", "/projects"));
        Assert.Equal("Projekter", FavoriteShortcutNavigation.Describe("/projects", "", teacher: true).Title);
        Assert.Equal("Mine projekter", FavoriteShortcutNavigation.Describe("/projects/mine", "", teacher: false).Title);
    }

    [Theory]
    [InlineData(false, "/student")]
    [InlineData(true, "/teacher")]
    public async Task Renaming_overview_preserves_authenticated_home_destinations(bool teacher, string home)
    {
        using var api = new LayoutApi();
        using var context = await CreateContext(api, teacher);
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(home + "?from=overview#main-content");
        var layout = context.Render<MainLayout>();
        Assert.Equal(home, layout.Find("a.brand").GetAttribute("href"));
        Assert.Equal("page", layout.Find("a.brand").GetAttribute("aria-current"));
        Assert.All(layout.FindAll("header nav a[href='/library']"), link => Assert.Equal("Oversigt", link.TextContent));
        var calendar = Assert.Single(layout.FindAll(".lup-account a"), link => link.TextContent.Trim() == "Min kalender");
        Assert.Equal(teacher ? "/teacher/planner" : "/student/calendar", calendar.GetAttribute("href"));
        Assert.Equal(teacher ? "Undervisning" : "Genveje", calendar.ParentElement!.GetAttribute("aria-label"));
        Assert.Empty(layout.FindAll("header nav a[href='/teacher/planner'], header nav a[href='/student/calendar']"));
        Assert.Empty(layout.FindAll(".lup-account a[href='/characters']"));
        Assert.NotNull(layout.Find("footer a[href='/characters']"));
        navigation.NavigateTo("/courses");
        layout.WaitForAssertion(() => Assert.False(layout.Find("a.brand").HasAttribute("aria-current")));
        Assert.Equal("Min profil", Assert.Single(layout.FindAll(".lup-account a[href='/profile']")).TextContent.Trim());
        Assert.Empty(layout.FindAll(".lup-account a[href='/universe'], .lup-account a[href='/settings']"));
        Assert.Single(layout.FindComponents<Stub<ThemePicker>>());
    }

    [Fact]
    public async Task Preview_menu_keeps_the_exit_action_and_hides_the_teachers_personal_profile()
    {
        using var api = new LayoutApi();
        using var context = await CreateContext(api);
        context.ViewAs.Enter("preview-student", null);
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("/student");
        var layout = context.Render<MainLayout>();

        Assert.Equal("page", layout.Find("a.brand").GetAttribute("aria-current"));
        Assert.NotNull(layout.Find(".lup-account a[href='/student/calendar']"));
        Assert.Empty(layout.FindAll(".lup-account a[href='/teacher/planner']"));
        Assert.Empty(layout.FindAll(".lup-account a[href='/dagens-citat']"));
        Assert.Equal("Elev", layout.Find(".lup-account-name").TextContent.Trim());
        Assert.Equal("E", layout.Find(".lup-account .avatar").TextContent.Trim());
        Assert.Empty(layout.FindAll(".lup-account a[href='/profile'], .lup-account a[href='/universe'], .lup-account a[href='/settings']"));
        Assert.Contains(layout.FindAll(".lup-account button"), button => button.TextContent.Trim() == "Afslut elev-visning");
        Assert.Single(layout.FindComponents<Stub<ThemePicker>>());
    }

    [Fact]
    public async Task Footer_keeps_its_visit_name_during_navigation_and_the_logo_keeps_the_official_identity()
    {
        using var api = new LayoutApi();
        using var context = await CreateContext(api);
        await context.Auth.LogoutLocalAsync();
        var layout = context.Render<MainLayout>();
        var first = layout.Find(".footer-brand").TextContent;
        Assert.Contains(Mercantec.Tech.Web.Branding.LupIdentity.Expansions,
            expansion => first == "LUP · " + expansion.Name);
        Assert.Equal("LUP – Lokal UndervisningsPlatform", layout.Find("a.brand").GetAttribute("aria-label"));
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("/sources");
        layout.WaitForAssertion(() => Assert.Equal(first, layout.Find(".footer-brand").TextContent));
    }

    [Fact]
    public async Task The_LUP_home_link_is_marked_only_when_its_home_page_is_current()
    {
        using var api = new LayoutApi();
        using var context = await CreateContext(api);
        await context.Auth.LogoutLocalAsync();
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/");
        var layout = context.Render<MainLayout>();
        Assert.Equal("page", layout.Find("a.brand").GetAttribute("aria-current"));
        Assert.Contains("is-current", layout.Find("a.brand").ClassList);
        navigation.NavigateTo("/sources");
        layout.WaitForAssertion(() => Assert.Null(layout.Find("a.brand").GetAttribute("aria-current")));
        Assert.DoesNotContain("is-current", layout.Find("a.brand").ClassList);
        navigation.NavigateTo("/?from=overview");
        layout.WaitForAssertion(() => Assert.Equal("page", layout.Find("a.brand").GetAttribute("aria-current")));
    }

    [Fact]
    public async Task Profile_keeps_visited_editors_and_handles_fragment_clicks_and_browser_navigation()
    {
        using var api = new LayoutApi();
        using var context = await CreateContext(api, teacher: false);
        context.ComponentFactories.AddStub<ProfilePhotoEditor>();
        context.ComponentFactories.AddStub<ProfileGitHub>();
        context.ComponentFactories.AddStub<SamspilPanel>();
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/profile");
        var profile = context.Render<Profile>();

        string? Selected() => Assert.Single(profile.FindAll(".profile-jump-links a[aria-current='location']")).GetAttribute("href");
        Assert.Equal("/profile#mit-univers", Selected());
        Assert.Empty(profile.FindComponents<Stub<ProfilePhotoEditor>>());
        Assert.Empty(profile.FindComponents<Stub<SamspilPanel>>());
        Assert.Empty(profile.FindComponents<Stub<ProfileGitHub>>());

        profile.Find("a[href='/profile#profilfoto']").Click();
        Assert.Equal("/profile#profilfoto", Selected());
        Assert.True(profile.Find("#mit-univers").HasAttribute("hidden"));
        var editor = profile.FindComponent<Stub<ProfilePhotoEditor>>().Instance;

        profile.Find("a[href='/profile#samspil']").Click();
        Assert.Equal("/profile#samspil", Selected());
        Assert.True(profile.FindComponent<Stub<SamspilPanel>>().Instance.Parameters.Get(panel => panel.LoadResult));

        navigation.NavigateTo("/profile?github=return#github");
        profile.WaitForAssertion(() => Assert.Equal("/profile#github", Selected()));
        Assert.Single(profile.FindComponents<Stub<ProfileGitHub>>());
        navigation.NavigateTo("/profile#profilfoto");
        profile.WaitForAssertion(() => Assert.Equal("/profile#profilfoto", Selected()));
        Assert.Same(editor, profile.FindComponent<Stub<ProfilePhotoEditor>>().Instance);
        Assert.True(profile.Find("#github").HasAttribute("hidden"));

        navigation.NavigateTo("/profile#konto");
        profile.WaitForAssertion(() => Assert.Equal("/profile#konto", Selected()));
        Assert.False(profile.Find("#konto").HasAttribute("hidden"));
        Assert.Equal(["/student", "/lectio", "/rights", "/privacy", "/help"],
            profile.FindAll("#konto nav a").Select(link => link.GetAttribute("href") ?? "").ToArray());
        Assert.Empty(profile.FindAll("#konto dl, #konto .copy"));
        Assert.Single(profile.FindAll("#konto .logout"));

        navigation.NavigateTo("/profile#ukendt");
        profile.WaitForAssertion(() => Assert.Equal("/profile#mit-univers", Selected()));
        Assert.False(profile.Find("#mit-univers").HasAttribute("hidden"));
    }

    [Fact]
    public void Account_shows_a_readable_login_and_copies_only_the_email()
    {
        using var context = new BunitContext();
        const string email = "elev@example.test";
        context.JSInterop.SetupVoid("navigator.clipboard.writeText", email).SetVoidResult();
        var loggedOut = false;
        var account = context.Render<ProfileAccount>(p => p
            .Add(c => c.LoginMethod, "microsoft-school")
            .Add(c => c.Email, email)
            .Add(c => c.OverviewHref, "/student")
            .Add(c => c.Logout, () => { loggedOut = true; }));

        Assert.Equal("Microsoft (skolekonto)", account.FindAll("dd").Last().TextContent);
        account.Find("button.copy").Click();
        Assert.Contains("kopieret", account.Find("[role=status]").TextContent);
        Assert.False(loggedOut);
        account.Find("button.logout").Click();
        Assert.True(loggedOut);
    }

    [Fact]
    public async Task Profile_opens_the_linked_section_and_keeps_personal_content_out_of_student_preview()
    {
        using var api = new LayoutApi();
        using var context = await CreateContext(api);
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("/profile#indstillinger");
        var profile = context.Render<Profile>();
        Assert.False(profile.Find("#indstillinger").HasAttribute("hidden"));
        Assert.True(profile.Find("#mit-univers").HasAttribute("hidden"));
        context.ViewAs.Enter("preview-student", null);
        profile.WaitForAssertion(() => Assert.Empty(profile.FindAll(".profile-identity, #konto, #mit-univers, .profile-jump-links")));
        Assert.Contains("Afslut elevvisning", profile.Markup);
    }

    [Fact]
    public async Task Saving_and_resetting_the_profile_name_update_both_the_profile_and_menu()
    {
        using var api = new LayoutApi { ProfileName = "Kasper H." };
        using var context = await CreateContext(api);
        context.ComponentFactories.AddStub<ProfilePhotoEditor>();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("/profile");
        var layout = context.Render<MainLayout>(parameters => parameters.Add(x => x.Body, (RenderFragment)(builder =>
        {
            builder.OpenComponent<Profile>(0);
            builder.CloseComponent();
        })));

        layout.WaitForAssertion(() =>
        {
            Assert.Equal("Kasper H.", layout.Find("#profile-name").TextContent.Trim());
            Assert.Equal("Kasper H.", layout.Find(".lup-account-name").TextContent.Trim());
        });

        layout.Find(".profile-name-edit").Click();
        layout.Find("#profile-name-input").Input("   ");
        layout.Find(".profile-name-form").Submit();
        Assert.Contains("Skriv et navn", layout.Find("#profile-name-error").TextContent);
        Assert.Empty(api.ProfileUpdates);

        layout.Find("#profile-name-input").Input("  Kasper Ø  ");
        layout.Find(".profile-name-form").Submit();
        layout.WaitForAssertion(() =>
        {
            Assert.Equal("Kasper Ø", layout.Find("#profile-name").TextContent.Trim());
            Assert.Equal("Kasper Ø", layout.Find(".lup-account-name").TextContent.Trim());
            Assert.Equal("Kasper Ø", Assert.Single(api.ProfileUpdates));
        });

        layout.Find(".profile-name-edit").Click();
        layout.FindAll(".profile-name-form button").Single(button => button.TextContent.Trim() == "Brug login-navn").Click();
        layout.WaitForAssertion(() =>
        {
            Assert.Equal("Testelev", layout.Find("#profile-name").TextContent.Trim());
            Assert.Equal("Testelev", layout.Find(".lup-account-name").TextContent.Trim());
            Assert.Null(api.ProfileUpdates[1]);
        });
    }

    private static async Task<LearningUiTestContext> CreateContext(LayoutApi api, bool teacher = true, Action<IServiceCollection>? configure = null)
    {
        var context = await LearningUiTestContext.CreateAsync(api, teacher: teacher, configure: services =>
        {
            services.AddSingleton<IAvatarClient>(new LayoutAvatarClient());
            services.AddSingleton<DemoWorld>();
            services.AddSingleton<LearningContext>();
            services.AddSingleton<NotebookClient>();
            services.AddSingleton<ProfileNameState>();
            configure?.Invoke(services);
        });
        context.ComponentFactories.AddStub<ThemeDecorations>();
        context.ComponentFactories.AddStub<ThemePicker>();
        context.ComponentFactories.AddStub<AvatarIcon>();
        context.ComponentFactories.AddStub<NotificationBell>();
        return context;
    }

    private sealed class ThemeJavaScript(TestJavaScriptRuntime inner) : IJSRuntime
    {
        private string theme = "christmas";
        public List<string> Selections { get; } = [];
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
            => InvokeAsync<TValue>(identifier, CancellationToken.None, args);
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (identifier == "lupTheme.get") return ValueTask.FromResult((TValue)(object)theme);
            if (identifier == "lupTheme.set")
            {
                theme = (string)args![0]!;
                Selections.Add(theme);
                return ValueTask.FromResult(default(TValue)!);
            }
            return inner.InvokeAsync<TValue>(identifier, cancellationToken, args);
        }
    }

    private sealed class LayoutApi : HttpMessageHandler
    {
        public string? ProfileName { get; set; }
        public List<string?> ProfileUpdates { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri?.AbsolutePath != "/api/me/profile")
                return new HttpResponseMessage(HttpStatusCode.NoContent);

            Assert.Equal(LearningUiTestContext.AccountId.ToString("D"), request.Headers.GetValues(ProfileNameRules.SubjectHeader).Single());
            if (request.Method == HttpMethod.Put)
            {
                var update = await request.Content!.ReadFromJsonAsync<UpdateProfileNameRequest>(cancellationToken);
                ProfileName = update!.DisplayName;
                ProfileUpdates.Add(ProfileName);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new ProfileNameDto(ProfileName))
            };
        }
    }

    private sealed class LayoutAvatarClient : IAvatarClient
    {
        public Task<AvatarProfileDto> GetAsync(CancellationToken ct = default, string? expectedSubject = null)
            => Task.FromResult(new AvatarProfileDto(AvatarEconomy.StarterId, [AvatarEconomy.StarterId],
                AvatarEconomy.InitialGold, AvatarEconomy.InitialLevel, AvatarEconomy.InitialItemIds, true, 0));
        private static Task<AvatarProfileDto> UnexpectedMutation() => throw new InvalidOperationException("Changing page layout must not change avatar data.");
        public Task<AvatarProfileDto> UnlockAsync(string avatarId, CancellationToken ct = default, string? expectedSubject = null) => UnexpectedMutation();
        public Task<AvatarProfileDto> SelectAsync(string avatarId, CancellationToken ct = default, string? expectedSubject = null) => UnexpectedMutation();
        public Task<AvatarProfileDto> ImportLegacyAsync(AvatarLegacyImportRequest request, CancellationToken ct = default, string? expectedSubject = null) => UnexpectedMutation();
        public Task<AvatarProfileDto> BuyItemAsync(string itemId, CancellationToken ct = default, string? expectedSubject = null) => UnexpectedMutation();
    }
}
