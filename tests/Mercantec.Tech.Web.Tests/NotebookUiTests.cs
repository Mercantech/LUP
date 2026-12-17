using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Notebooks;
using Mercantec.Tech.Web.Notion;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using NotebookPage = Mercantec.Tech.Web.Pages.Notebook.Index;

namespace Mercantec.Tech.Web.Tests;

public sealed class NotebookUiTests
{
    [Fact]
    public async Task ProjectNotebook_LinksToEachPageAndClosesEditorAndHistoryWhenRevoked()
    {
        using var api = new NotebookApi { ProjectId = Guid.NewGuid() };
        await using var context = await CreateContext(api);
        var panel = context.Render<Mercantec.Tech.Web.Components.ProjectNotebookPanel>(p => p
            .Add(x => x.ProjectId, api.ProjectId.Value).Add(x => x.HoldId, api.HoldId));
        panel.WaitForAssertion(() => Assert.Equal(2, panel.FindAll("a[href^='/notebook/']").Count));
        Assert.Contains("Din side", panel.Markup);
        panel.Find("input[type=search]").Input("Relationer");
        panel.WaitForAssertion(() => Assert.Contains("Relationer", panel.Find("a.result").TextContent));
        panel.Find("input[type=search]").Input("");
        panel.WaitForAssertion(() => Assert.Single(panel.FindAll("a.front")));
        var page = context.Render<NotebookPage>(p => p.Add(x => x.PageId, api.Page.Id));
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".nb-editor-root")));
        Assert.DoesNotContain(page.FindAll("button"), b => b.TextContent.Trim() is "Del" or "Ny underside" or "Ny note");
        Assert.DoesNotContain("/api/notebooks/mine", api.Requests);
        Assert.DoesNotContain("/api/notebooks/shared", api.Requests);
        Assert.Contains("Gruppen og holdets undervisere", page.Markup);
        Assert.Single(page.FindAll(".nb-document-bar a[href='/projects/group/" + api.ProjectId + "/notes']"));
        Button(page, "Historik").Click();
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".history li button")));
        page.Find(".history li button").Click();
        page.WaitForAssertion(() => Assert.Equal("Vi laver en prototype", page.Find(".history pre").TextContent));
        api.Revoked = true;
        await page.InvokeAsync(page.Instance.OnNotebookFocus);
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".nb-editor-root, .history")));
        Assert.DoesNotContain("Vi laver en prototype", page.Markup);
        Assert.Empty(api.Unexpected);
    }

    [Fact]
    public async Task Project_teacher_can_attach_a_file_to_a_comment_without_personal_notebook_rights()
    {
        using var api = new NotebookApi { ProjectId = Guid.NewGuid() };
        await using var context = await CreateContext(api, teacher: true);
        var page = context.Render<NotebookPage>(p => p.Add(x => x.PageId, api.Page.Id));
        page.WaitForElement(".nb-editor-root");
        Button(page, "Kommentarer").Click();
        page.WaitForElement(".nb-attachment-field input");
        page.Find(".nb-comments textarea").Input("Se mit eksempel");
        page.FindComponents<InputFile>().Single(f => f.Markup.Contains(".txt", StringComparison.Ordinal))
            .UploadFiles(InputFileContent.CreateFromBinary("Test"u8.ToArray(), "test.txt", null, "text/plain"));
        Button(page, "Tilføj kommentar").Click();
        Assert.Contains("test.txt", page.WaitForElement(".nb-attachment").TextContent);
        Assert.DoesNotContain(page.FindAll("button"), b => b.TextContent.Trim() is "Del" or "Ny underside" or "Ny note");
        Assert.Empty(api.Unexpected);
    }

    [Fact]
    public async Task Typing_enables_create_and_find_buttons_without_blurring_the_input()
    {
        using var api = new NotebookApi();
        await using var context = await CreateContext(api);
        var page = context.Render<NotebookPage>(p => p.Add(x => x.PageId, api.Page.Id));
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".nb-title-input")));

        Button(page, "Ny note").Click();
        Assert.True(Button(page, "Opret").HasAttribute("disabled"));
        page.Find(".nb-create-form input").Input("Mit nye emne");
        Assert.False(Button(page, "Opret").HasAttribute("disabled"));
        page.Find(".nb-create-form input").Input("");
        Assert.True(Button(page, "Opret").HasAttribute("disabled"));

        Button(page, "Del").Click();
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".nb-search-user input")));
        Assert.True(Button(page, "Find").HasAttribute("disabled"));
        page.Find(".nb-search-user input").Input("E");
        Assert.True(Button(page, "Find").HasAttribute("disabled"));
        page.Find(".nb-search-user input").Input("Emil");
        Assert.False(Button(page, "Find").HasAttribute("disabled"));
        Assert.Empty(api.Unexpected);
    }

    [Fact]
    public async Task Comments_preserve_typed_metadata_and_the_mounted_editor()
    {
        using var api = new NotebookApi();
        NotebookJavascript? javascript = null;
        await using var context = await LearningUiTestContext.CreateAsync(api, configure: services =>
        {
            var original = (IJSRuntime)services.Last(s => s.ServiceType == typeof(IJSRuntime)).ImplementationInstance!;
            javascript = new(original);
            services.AddSingleton<IJSRuntime>(javascript);
            services.AddSingleton<NotebookClient>(); services.AddSingleton<NotionClient>();
        });
        var page = context.Render<NotebookPage>(p => p.Add(x => x.PageId, api.Page.Id));
        page.WaitForAssertion(() => Assert.Equal(1, javascript!.Editor.Mounts));

        page.Find(".nb-title-input").Input("Min titel under redigering");
        page.Find(".nb-sidebar-toggle").Click();
        Assert.Equal("false", page.Find(".nb-sidebar-toggle").GetAttribute("aria-expanded"));
        Assert.True(page.Find("#notion-sidebar").HasAttribute("hidden"));
        page.Find(".nb-sidebar-toggle").Click();
        Assert.Equal("true", page.Find(".nb-sidebar-toggle").GetAttribute("aria-expanded"));
        Button(page, "Kommentarer").Click();
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".nb-comments textarea")));
        page.Find(".nb-comments textarea").Input("Kan vi drøfte denne løsning?");
        Button(page, "Tilføj kommentar").Click();

        page.WaitForAssertion(() => Assert.Contains("Kan vi drøfte denne løsning?", page.Find(".nb-comments").TextContent));
        Assert.Equal("Min titel under redigering", page.Find(".nb-title-input").GetAttribute("value"));
        Assert.Equal(1, javascript!.Editor.Mounts);
        Assert.Equal(0, javascript.Editor.Destroys);
        await page.Instance.OnNotionStatus("saved", "");
        Assert.Equal("Gemt i skyen", page.Find(".nb-save").TextContent);
        Assert.Empty(page.FindAll("section[aria-label='Tilbagelinks']"));
        Assert.Single(page.FindAll("#notion-sidebar [aria-current='page']"));
        Assert.Empty(api.Unexpected);
    }

    [Fact]
    public async Task Shared_reader_has_no_comment_or_share_controls_and_revocation_clears_document()
    {
        using var api = new NotebookApi { Reader = true };
        NotebookJavascript? javascript = null;
        await using var context = await LearningUiTestContext.CreateAsync(api, configure: services =>
        {
            var original = (IJSRuntime)services.Last(s => s.ServiceType == typeof(IJSRuntime)).ImplementationInstance!;
            javascript = new(original);
            services.AddSingleton<IJSRuntime>(javascript);
            services.AddSingleton<NotebookClient>(); services.AddSingleton<NotionClient>();
        });
        var page = context.Render<NotebookPage>(p => p.Add(x => x.PageId, api.Page.Id));
        page.WaitForAssertion(() => Assert.Equal(1, javascript!.Editor.ReadOnlyMounts));
        Assert.Empty(page.FindAll(".nb-title-input"));
        Assert.Empty(page.FindAll("section[aria-label='Tilbagelinks']"));
        Assert.Single(page.FindAll("#notion-sidebar .notion-page-list [aria-current='page']"));
        Assert.Empty(page.FindAll("#notion-sidebar .nb-tree-more, #notion-sidebar [draggable='true']"));
        Assert.DoesNotContain(page.FindAll("button"), b => b.TextContent.Trim() is "Kommentarer" or "Del");
        Assert.DoesNotContain(api.Requests, p => p.EndsWith("/comments", StringComparison.Ordinal));

        await page.InvokeAsync(page.Instance.OnNotebookFocus);
        Assert.Equal(1, javascript!.Editor.SetContexts);
        Assert.Equal(1, javascript.Editor.ReadOnlyMounts);
        Assert.Equal(0, javascript.Editor.AppliedStates);

        api.Revoked = true;
        await page.InvokeAsync(page.Instance.OnNotebookFocus);

        page.WaitForAssertion(() => Assert.Contains("Adgangen til siden er trukket tilbage", page.Markup));
        Assert.Empty(page.FindAll(".nb-reader-title"));
        Assert.DoesNotContain(page.FindAll("button"), b => b.TextContent.Trim() == "Vis flere sider");
        Assert.Equal(1, javascript!.Editor.Destroys);
        Assert.Empty(api.Unexpected);
    }

    [Fact]
    public async Task Search_finds_a_collapsed_child_and_keeps_the_personal_document_open()
    {
        using var api = new NotebookApi();
        await using var context = await CreateContext(api);
        var page = context.Render<NotebookPage>(p => p.Add(x => x.PageId, api.Page.Id));
        page.WaitForAssertion(() => Assert.Single(page.FindAll("#notion-sidebar [aria-current='page']")));
        var toggle = page.Find("#notion-sidebar .notion-branch-toggle");
        if (toggle.GetAttribute("aria-expanded") == "true") toggle.Click();
        Assert.DoesNotContain(api.Child.Title, page.Find(".notion-page-list").TextContent);
        page.Find("#notion-sidebar .notion-branch-toggle").Click();
        Assert.Contains(api.Child.Title, page.Find(".notion-page-list").TextContent);
        page.Find("#notion-sidebar .notion-branch-toggle").Click();
        page.Find("#notion-page-search").Input(api.Child.Title);
        page.WaitForAssertion(() => Assert.Equal(api.Child.Id.ToString(),
            Assert.Single(page.FindAll(".notion-page-list [data-page-id]")).GetAttribute("data-page-id")));
        Assert.Equal(api.Page.Title, page.Find(".nb-title-input").GetAttribute("value"));
        Assert.Empty(api.Unexpected);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Create_shortcuts_respect_the_open_notebooks_write_access(bool reader)
    {
        using var api = new NotebookApi { Reader = reader };
        await using var context = await CreateContext(api);
        var page = context.Render<NotebookPage>(p => p.Add(x => x.PageId, api.Page.Id));
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".notion-page[aria-current=page]")));

        await page.InvokeAsync(() => page.Instance.OnNotebookShortcut("new-child"));
        if (reader)
        {
            await page.InvokeAsync(() => page.Instance.OnNotebookShortcut("new-page"));
            Assert.Empty(page.FindAll(".nb-create-form"));
        }
        else
        {
            Assert.Equal("Ny underside", page.Find(".nb-create-form h3").TextContent);
            Assert.Single(page.FindAll(".nb-create-form input"));
        }
        Assert.Empty(api.Unexpected);
    }

    [Theory]
    [InlineData("/journal", false)]
    [InlineData("/teacher/notebook-templates", true)]
    public async Task Journal_and_templates_use_the_page_explorer_and_keep_their_own_actions(string route, bool teacher)
    {
        using var api = new NotebookApi();
        await using var context = await CreateContext(api, teacher);
        var path = teacher ? $"{route}/{api.Template.Id}" : route;
        context.Services.GetRequiredService<NavigationManager>().NavigateTo(path);
        var page = context.Render<NotebookPage>(p => p.Add(x => x.TemplateId, teacher ? api.Template.Id : null));
        page.WaitForAssertion(() => Assert.Single(page.FindAll("#notion-sidebar #notion-page-search")));
        Assert.Contains(teacher ? api.Template.Title : api.Child.Title, page.Find("#notion-sidebar .notion-page-list").TextContent);
        Assert.Single(page.FindAll(teacher ? ".nb-template-status" : ".nb-journal-library"));
        if (teacher)
        {
            await page.InvokeAsync(() => page.Instance.OnNotebookShortcut("new-child"));
            Assert.Empty(page.FindAll(".nb-create-form"));
            await page.InvokeAsync(() => page.Instance.OnNotebookShortcut("new-page"));
            Assert.Equal("Ny skabelon", page.Find(".nb-create-form h3").TextContent);
        }
        Assert.Empty(page.FindAll("[aria-label='Tilbagelinks']"));
        Assert.Empty(api.Unexpected);
    }

    private static Task<LearningUiTestContext> CreateContext(NotebookApi api, bool teacher = false)
        => LearningUiTestContext.CreateAsync(api, teacher: teacher, configure: services =>
        {
            var runtime = (IJSRuntime)services.Last(s => s.ServiceType == typeof(IJSRuntime)).ImplementationInstance!;
            services.AddSingleton<IJSRuntime>(new NotebookJavascript(runtime));
            services.AddSingleton<NotebookClient>(); services.AddSingleton<NotionClient>();
        });

    private static AngleSharp.Dom.IElement Button(IRenderedComponent<NotebookPage> page, string label)
        => page.FindAll("button").Single(b => b.TextContent.Trim() == label);

    private sealed class NotebookJavascript(IJSRuntime original) : IJSRuntime
    {
        public EditorModule Editor { get; } = new();
        private readonly SidebarModule _sidebar = new();
        public ValueTask<TValue> InvokeAsync<TValue>(string id, object?[]? args) => InvokeAsync<TValue>(id, CancellationToken.None, args);
        public ValueTask<TValue> InvokeAsync<TValue>(string id, CancellationToken ct, object?[]? args)
        {
            if (id == "import") return ValueTask.FromResult((TValue)(object)(
                args?.FirstOrDefault()?.ToString()?.Contains("notion-sidebar", StringComparison.Ordinal) == true
                    ? (IJSObjectReference)_sidebar : Editor));
            return original.InvokeAsync<TValue>(id, ct, args);
        }
    }
    private sealed class SidebarModule : IJSObjectReference
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string id, object?[]? args) => InvokeAsync<TValue>(id, CancellationToken.None, args);
        public ValueTask<TValue> InvokeAsync<TValue>(string id, CancellationToken ct, object?[]? args) => id == "mount"
            ? ValueTask.FromResult(JsonSerializer.Deserialize<TValue>("""{"mobile":false,"desktopOpen":true}""", JsonSerializerOptions.Web)!)
            : ValueTask.FromResult(default(TValue)!);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private sealed class EditorModule : IJSObjectReference
    {
        public int Mounts, ReadOnlyMounts, Destroys, SetContexts, AppliedStates;
        public ValueTask<TValue> InvokeAsync<TValue>(string id, object?[]? args) => InvokeAsync<TValue>(id, CancellationToken.None, args);
        public ValueTask<TValue> InvokeAsync<TValue>(string id, CancellationToken ct, object?[]? args)
        {
            if (id == "mount") Mounts++;
            if (id == "mountReadOnly") ReadOnlyMounts++;
            if (id == "destroy") Destroys++;
            if (id == "setContext") SetContexts++;
            if (id == "applyReadOnlyState") AppliedStates++;
            if (id == "hasUnsavedChanges") return ValueTask.FromResult((TValue)(object)false);
            return ValueTask.FromResult(default(TValue)!);
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private sealed class NotebookApi : HttpMessageHandler
    {
        private readonly Guid _notebook = Guid.NewGuid(), _sharedNotebook = Guid.NewGuid();
        public bool Reader, Revoked;
        public Guid? ProjectId;
        public Guid HoldId = Guid.NewGuid();
        public NotebookPageSummary Page { get; }
        public NotebookPageSummary Child { get; }
        public NotebookTemplateView Template { get; } = new(Guid.NewGuid(), Guid.NewGuid(), "Ugens refleksion", "weekly", true, 1, DateTimeOffset.UtcNow);
        public List<string> Requests { get; } = [];
        public List<string> Unexpected { get; } = [];
        private readonly List<NotebookCommentView> _comments = [];
        public NotebookApi()
        {
            Page = new(Guid.NewGuid(), _notebook, "Databaseovervejelser", null, "note", ["sql"], null, null, null, DateTimeOffset.UtcNow, 1);
            Child = Page with { Id = Guid.NewGuid(), Title = "Relationer", ParentPageId = Page.Id, Kind = "journal" };
        }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            Requests.Add(path);
            var notebook = Reader ? _sharedNotebook : _notebook;
            var page = Page with { NotebookId = notebook };
            NotebookPageSummary[] visiblePages = Reader ? [page] : [page, Child];
            var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
            var matching = visiblePages.Where(p => p.Title.Contains(query["search"] ?? "", StringComparison.OrdinalIgnoreCase)
                && (string.IsNullOrEmpty(query["kind"]) || p.Kind == query["kind"])).ToArray();
            var tree = visiblePages.Select(p => new NotionPageLink(p.Id, p.Title, p.ParentPageId)).ToArray();
            var document = visiblePages.FirstOrDefault(p => path == $"/api/notebooks/pages/{p.Id}/context");
            object? body = path switch
            {
                "/api/notebooks/profile" => null,
                var p when ProjectId is Guid id && p == $"/api/group-projects/{id}/logbook" =>
                    new ProjectLogbook(id, new(2026, 12, 16), new(2026, 12, 1), new(2026, 12, 31), false,
                        [], null, new(2026, 12, 16), false, "", 0, null, [], [], false, 20, 10),
                var p when ProjectId is Guid project && p == $"/api/notebooks/projects/{project}" =>
                    new ProjectNotebookInfo(notebook, project, HoldId, "Projektgruppen", true, true, false,
                    [new(page.Id, page.Title, null, false, false, DateTimeOffset.UtcNow, 1, "Maja"),
                     new(Child.Id, Child.Title, Guid.NewGuid(), false, true, DateTimeOffset.UtcNow, 0, null)]),
                var p when p == $"/api/notebooks/pages/{page.Id}/project-history" =>
                    new ProjectNotebookChange[] { new(1, DateTimeOffset.UtcNow, ["Maja"]) },
                var p when p == $"/api/notebooks/pages/{page.Id}/project-history/1" =>
                    new ProjectNotebookText(1, "Vi laver en prototype"),
                "/api/notebooks/mine" => new NotebookInfo(_notebook, LearningUiTestContext.AccountId, "Testelev", true, true),
                "/api/notebooks/shared" => Reader ? new[] { page } : Array.Empty<NotebookPageSummary>(),
                "/api/notebooks/templates" => new[] { Template },
                var p when p == $"/api/notebooks/templates/{Template.Id}/context" => new NotebookDocumentContext(Template.DocumentId, null, Template.Title, "template", true, true, false, false, "AA==", DateTimeOffset.UtcNow, 1, null, [], []),
                "/api/notebooks/today" => new DateOnly(2026, 11, 7),
                "/api/notion/holds" => Array.Empty<NotionHold>(),
                var p when p == $"/api/notebooks/{notebook}/pages" => new NotebookPageList(matching, matching.Length),
                var p when p == $"/api/notebooks/{notebook}/shares" => Array.Empty<NotebookShareView>(),
                _ when document is not null => new NotebookDocumentContext(document.Id, notebook, document.Title, document.Kind, true, !Reader, !Reader, !Reader, query["knownRevision"] is null ? "AA==" : null, DateTimeOffset.UtcNow, 1, null, tree, document.Tags, ProjectId: ProjectId),
                _ => null
            };
            if (path.EndsWith("/context", StringComparison.Ordinal) && Revoked) return new(HttpStatusCode.NotFound);
            if (path == $"/api/notebooks/pages/{Page.Id}/assets")
            {
                var field = Assert.Single(Assert.IsType<MultipartFormDataContent>(request.Content));
                Assert.Equal("Test", await field.ReadAsStringAsync(ct));
                body = new NotionAssetView(Guid.NewGuid(), "test.txt", "text/plain", "download", 4);
            }
            if (path == $"/api/notebooks/pages/{Page.Id}/comments")
            {
                if (request.Method == HttpMethod.Post)
                {
                    var input = await request.Content!.ReadFromJsonAsync<AddNotebookComment>(ct);
                    var comment = new NotebookCommentView(Guid.NewGuid(), LearningUiTestContext.AccountId, "Testelev", input!.Text, DateTimeOffset.UtcNow,
                        input.AttachmentId, input.AttachmentId == null ? null : "test.txt");
                    _comments.Add(comment); body = comment;
                }
                else body = _comments.ToArray();
            }
            if (path == "/api/notebooks/profile") return new(HttpStatusCode.NoContent);
            if (body is null) { Unexpected.Add(path); return new(HttpStatusCode.NotFound); }
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
        }
    }
}
