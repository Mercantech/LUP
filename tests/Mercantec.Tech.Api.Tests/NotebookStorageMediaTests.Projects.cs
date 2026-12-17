using System.Text;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class NotebookStorageMediaTests
{
    private readonly Guid noor = Guid.NewGuid(), otherTeacher = Guid.NewGuid();

    private NotebooksController Notes(Guid subject, bool isTeacher = false) => new(db, new(db))
    {
        ControllerContext = new() { HttpContext = new DefaultHttpContext { User = User(subject, isTeacher) } }
    };

    private async Task<(ProjectNotebookInfo Duo, ProjectNotebookInfo Solo)> CreateProjectNotebooks()
    {
        var hold = new Hold { Id = Guid.NewGuid(), Name = "H3", Forloeb = new()
            { Id = Guid.NewGuid(), Name = "Programmering", CreatedBySub = teacher } };
        Membership Member(Guid sub, string name) => new()
            { Id = Guid.NewGuid(), Hold = hold, UserSub = sub, DisplayName = name };
        LearningGroup Group(string name, params Membership[] roster) => new()
        {
            Id = Guid.NewGuid(), HoldId = hold.Id, Name = name,
            Members = roster.Select(m => new LearningGroupMember { Membership = m }).ToList()
        };
        var first = Group("Duo", Member(pupil, "Alex"), Member(peer, "Alex"));
        var second = Group("Solo", Member(noor, "Noor"));
        db.LearningGroups.AddRange(first, second);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return (Value<ProjectNotebookInfo>(await Notes(pupil).ProjectNotebook(first.Id, default)),
            Value<ProjectNotebookInfo>(await Notes(noor).ProjectNotebook(second.Id, default)));
    }

    [Fact]
    public async Task ProjectNotebook_CreatesDistinctStablePagesAndSeparatesPersonalWork()
    {
        var (duo, solo) = await CreateProjectNotebooks();
        Assert.Equal(2, await db.Notebooks.CountAsync(n => n.ProjectId != null && n.OwnerSub == null));
        Assert.Equal(3, duo.Pages.Length);
        Assert.Equal(2, solo.Pages.Length);
        Assert.Equal(2, duo.Pages.Where(p => p.MembershipId != null).Select(p => p.Title).Distinct().Count());
        Assert.Single(duo.Pages, p => p.IsMyPage);
        Assert.NotEqual(duo.NotebookId, solo.NotebookId);
        Assert.Equal(notebookId, Value<NotebookInfo>(await Notes(pupil).Mine(default)).Id);
        Assert.IsType<NotFoundResult>(await Notes(peer).Context(pageId, default));
        Assert.IsType<NotFoundResult>(await Notes(pupil).GrantShare(duo.NotebookId, new(noor, null), default));
        Assert.IsType<NotFoundResult>(await Notes(pupil).Create(duo.NotebookId, new("Ekstra side"), default));
        var home = duo.Pages.Single(p => p.MembershipId == null);
        foreach (var page in duo.Pages)
        {
            Assert.True(Value<NotebookDocumentContext>(await Notes(peer).Context(page.Id, default)).CanEdit);
            Assert.True(Value<NotebookDocumentContext>(await Notes(pupil).Context(page.Id, default)).CanEdit);
            var teacherView = Value<NotebookDocumentContext>(await Notes(teacher, true).Context(page.Id, default));
            Assert.True(teacherView.CanEdit);
            Assert.True(teacherView.CanComment);
            Assert.False(teacherView.CanShare);
            if (page.Id != home.Id) Assert.Equal(home.Id, teacherView.Pages.Single(p => p.Id == page.Id).ParentPageId);
            Assert.IsType<NotFoundResult>(await Notes(otherTeacher, true).Context(page.Id, default));
            Assert.IsType<NotFoundResult>(await Notes(noor).Context(page.Id, default));
        }
        Assert.IsType<NotFoundResult>(await Notes(noor).ProjectNotebook(duo.ProjectId, default));
        Assert.IsType<NotFoundResult>(await Notes(otherTeacher, true).Pages(duo.NotebookId, default));
        Assert.IsType<NotFoundResult>(await Notes(noor).Pages(duo.NotebookId, default, "Alex"));
        Assert.IsType<NotFoundResult>(await Notes(noor).Tree(duo.NotebookId, default));
        Assert.IsType<NotFoundResult>(await Notes(noor).Graph(duo.NotebookId, default));
        Assert.DoesNotContain(Value<TeacherNotebookView[]>(await Notes(teacher, true).Teacher(default)),
            n => n.Id == duo.NotebookId || n.Id == solo.NotebookId);
        await Notes(teacher, true).AddComment(home.Id, new("Hvem tester løsningen?"), default);
        Assert.Equal(teacher, Assert.Single(Value<NotebookCommentView[]>(await Notes(peer).Comments(home.Id, default))).AuthorSub);
        Assert.IsType<NotFoundResult>(await Notes(otherTeacher, true).Comments(home.Id, default));
    }

    [Fact]
    public async Task ProjectNotebook_MovingMembersRevokesLiveWritesAndMediaAndPreservesHistoryOnReentry()
    {
        var (duo, solo) = await CreateProjectNotebooks();
        var page = duo.Pages.Single(p => p.MembershipId != null && !p.IsMyPage);
        var document = new AuthorizeNotionCollaboration($"notebook:{page.Id}");
        var grant = Value<NotionCollaborationAccess>(await Notes(peer).AuthorizeDocument(document, default));
        Assert.Equal(peer, grant.ProjectEditorSub);
        var teacherGrant = Value<NotionCollaborationAccess>(await Notes(teacher, true).AuthorizeDocument(document, default));
        Assert.Equal(teacher, teacherGrant.ProjectEditorSub);
        Assert.Equal("Underviser", teacherGrant.ProjectEditorRole);
        Assert.Null(grant.ProjectEditorRole);
        Assert.IsType<NotFoundResult>(await Notes(otherTeacher, true).AuthorizeDocument(document, default));
        var bytes = Encoding.ASCII.GetBytes("0000ftypisom00000000");
        var asset = Value<NotionAssetView>(await Media(pupil).Upload(page.Id,
            new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", "bilag.mp4"), default));
        var edit = Projection(assets: [asset.Id]) with
        {
            LifecycleVersion = grant.LifecycleVersion, EditorName = "Ali",
            Contributors = [new(pupil, "Maja"), new(peer, "Ali")]
        };
        Assert.IsType<OkObjectResult>(await Store().WriteState(page.Id, edit, default));
        Assert.IsType<OkObjectResult>(await Store().WriteState(page.Id, edit, default));
        var change = Assert.Single(Value<ProjectNotebookChange[]>(await Notes(pupil).ProjectHistory(page.Id, default)));
        Assert.Equal(new[] { "Maja", "Ali" }, change.Contributors);
        Assert.Equal(edit.PlainText, Value<ProjectNotebookText>(await Notes(teacher, true).ProjectText(page.Id, change.Revision, default)).Text);
        Assert.IsType<NotFoundResult>(await Notes(noor).ProjectHistory(page.Id, default));
        Assert.IsType<NotFoundResult>(await Notes(noor).ProjectText(page.Id, change.Revision, default));
        Assert.Equal(page.Id, Assert.Single(Value<NotebookPageList>(await Notes(peer).Pages(duo.NotebookId, default, "async")).Items).Id);
        var memberMedia = Media(peer);
        var url = Value<NotionAssetAccess>(await memberMedia.Access(asset.Id, default)).Url;
        var browser = Media(null);
        browser.Request.Headers.Cookie = memberMedia.Response.Headers.SetCookie.ToString().Split(';')[0];
        var ticket = Uri.UnescapeDataString(url.Split("ticket=")[1]);
        Assert.IsType<NotFoundResult>(await Media(noor).Access(asset.Id, default));
        Assert.IsType<UnauthorizedResult>(await Media(noor).Content(asset.Id, default, ticket));
        Assert.IsType<UnauthorizedResult>(await Media(null).Content(asset.Id, default, ticket));
        Assert.IsType<FileStreamResult>(await browser.Content(asset.Id, default, ticket));
        Assert.IsType<OkObjectResult>(await Media(teacher, true).Access(asset.Id, default));
        db.ChangeTracker.Clear();

        async Task Move(Guid from, Guid to)
        {
            var link = await db.LearningGroupMembers.SingleAsync(m => m.GroupId == from && m.MembershipId == page.MembershipId);
            db.LearningGroupMembers.Remove(link);
            db.LearningGroupMembers.Add(new() { GroupId = to, MembershipId = link.MembershipId });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }
        await Move(duo.ProjectId, solo.ProjectId);
        Assert.IsType<NotFoundResult>(await Notes(peer).Context(page.Id, default));
        Assert.IsType<NotFoundResult>(await Notes(peer).AuthorizeDocument(document, default));
        Assert.IsType<NotFoundResult>(await browser.Content(asset.Id, default, ticket));
        Assert.IsType<ConflictObjectResult>(await Store().WriteState(page.Id, edit with { Fingerprint = new('b', 64) }, default));
        Assert.True(Value<ProjectNotebookInfo>(await Notes(pupil).ProjectNotebook(duo.ProjectId, default)).Pages.Single(p => p.Id == page.Id).FormerMember);
        var newPage = Value<ProjectNotebookInfo>(await Notes(peer).ProjectNotebook(solo.ProjectId, default)).Pages.Single(p => p.IsMyPage);
        Assert.NotEqual(page.Id, newPage.Id);

        await Move(solo.ProjectId, duo.ProjectId);
        var returned = Value<ProjectNotebookInfo>(await Notes(peer).ProjectNotebook(duo.ProjectId, default));
        Assert.Equal(page.Id, returned.Pages.Single(p => p.IsMyPage).Id);
        Assert.Equal(3, returned.Pages.Length);
        var restored = Value<NotebookDocumentContext>(await Notes(peer).Context(page.Id, default));
        Assert.True(restored.LifecycleVersion > grant.LifecycleVersion);
        Assert.Equal(edit.StateBase64, restored.StateBase64);
        Assert.Equal(1, restored.Revision);
        Assert.IsType<ConflictObjectResult>(await Store().WriteState(page.Id, edit with { Fingerprint = new('c', 64) }, default));
    }

    [Fact]
    public async Task Teacher_history_rechecks_the_active_hold_and_keeps_personal_pages_read_only()
    {
        var (duo, _) = await CreateProjectNotebooks();
        var page = duo.Pages.Single(p => p.IsMyPage);
        var auth = new AuthorizeNotionCollaboration($"notebook:{page.Id}");
        var grant = Value<NotionCollaborationAccess>(await Notes(teacher, true).AuthorizeDocument(auth, default));
        Assert.False(Value<NotebookDocumentContext>(await Notes(teacher, true).Context(pageId, default)).CanEdit);
        var edit = Projection() with
        {
            LifecycleVersion = grant.LifecycleVersion,
            Contributors = [new(pupil, "Alex"), new(grant.ProjectEditorSub, "Sofie", grant.ProjectEditorRole)]
        };
        Assert.IsType<ConflictObjectResult>(await Store().WriteState(page.Id, edit with
            { Contributors = [new(otherTeacher, "Louise", "Underviser")] }, default));
        Assert.IsType<OkObjectResult>(await Store().WriteState(page.Id, edit, default));
        var revision = Assert.Single(Value<ProjectNotebookChange[]>(await Notes(peer).ProjectHistory(page.Id, default)));
        Assert.Equal(new[] { "Alex", "Sofie (underviser)" }, revision.Contributors);
        Assert.NotEqual(default, revision.SavedAtUtc);
        await db.Forloeb.Where(f => f.CreatedBySub == teacher).ExecuteUpdateAsync(s => s.SetProperty(f => f.CreatedBySub, otherTeacher));
        Assert.IsType<NotFoundResult>(await Notes(teacher, true).AuthorizeDocument(auth, default));
        Assert.IsType<ConflictObjectResult>(await Store().WriteState(page.Id, edit with { Fingerprint = new('b', 64) }, default));
        Assert.Single(await db.ProjectNotebookRevisions.ToListAsync());
    }

    [Fact]
    public async Task Project_comment_attachments_are_scoped_to_the_author_and_page_and_download_requires_access()
    {
        var (duo, _) = await CreateProjectNotebooks();
        var home = duo.Pages.Single(p => p.MembershipId == null).Id;
        var bytes = Encoding.UTF8.GetBytes("Eksempel på en test");
        IFormFile File() => new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", "test.txt");
        Assert.IsType<NotFoundResult>(await Media(teacher, true).Upload(pageId, File(), default));
        Assert.IsType<NotFoundResult>(await Media(otherTeacher, true).Upload(home, File(), default));
        var asset = Value<NotionAssetView>(await Media(teacher, true).Upload(home, File(), default));
        var input = new AddNotebookComment("Tilføj en test", asset.Id);
        Assert.IsType<NotFoundResult>(await Notes(teacher, true).AddComment(duo.Pages.Single(p => p.IsMyPage).Id, input, default));
        Assert.IsType<NotFoundResult>(await Notes(peer).AddComment(home, input, default));
        Assert.IsType<NotFoundResult>(await Notes(teacher, true).AddComment(pageId, input, default));
        var comment = Value<NotebookCommentView>(await Notes(teacher, true).AddComment(home, input, default));
        Assert.Equal(asset.Id, comment.AttachmentId);
        Assert.Equal("test.txt", comment.AttachmentName);
        var visible = Assert.Single(Value<NotebookCommentView[]>(await Notes(peer).Comments(home, default)));
        Assert.Equal(comment, visible);
        Assert.IsType<OkObjectResult>(await Media(peer).Access(asset.Id, default));
        Assert.IsType<NotFoundResult>(await Media(otherTeacher, true).Access(asset.Id, default));
        Assert.IsType<NotFoundResult>(await Media(noor).Access(asset.Id, default));
    }

    [Fact]
    public async Task ProjectNotebook_ArchiveClosesExistingRoomsAndAClaimKeepsTheOriginalPage()
    {
        var (duo, _) = await CreateProjectNotebooks();
        var page = duo.Pages.Single(p => p.IsMyPage);
        var m = await db.Memberships.SingleAsync(m => m.Id == page.MembershipId);
        m.UserSub = null;
        m.LectioId = "shadow";
        await db.SaveChangesAsync();
        Assert.IsType<NotFoundResult>(await Notes(pupil).Context(page.Id, default));
        m.UserSub = pupil;
        m.DisplayName = "Alex Jensen";
        await db.SaveChangesAsync();
        var context = Value<NotebookDocumentContext>(await Notes(pupil).Context(page.Id, default));
        Assert.Equal("Alex Jensen", context.Title);
        var hold = await db.Hold.SingleAsync(h => h.Id == duo.HoldId);
        hold.Archived = true;
        await db.SaveChangesAsync();
        Assert.IsType<NotFoundResult>(await Notes(pupil).Context(page.Id, default));
        Assert.IsType<ConflictObjectResult>(await Store().ReadState(page.Id, default, context.LifecycleVersion));
    }
}
