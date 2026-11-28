using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed class GitHubSubmissionSnapshotTests : IAsyncLifetime
{
    private const string FirstSha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string SecondSha = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private const string CommitBase = "https://github.com/school/quest-a/commit/";
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly Guid student = Guid.NewGuid(), teacher = Guid.NewGuid();
    private readonly GitHubFixture github = new();
    private AppDbContext db = null!;
    private HttpClient http = null!;
    private GitHubClassroomClient api = null!;
    private SubmissionView draft = null!;

    public async Task InitializeAsync()
    {
        await connection.OpenAsync();
        db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var hold = new Hold { Id = Guid.NewGuid(), Name = "H3", Forloeb = new() { Id = Guid.NewGuid(), Name = "Git", CreatedBySub = teacher } };
        db.Memberships.Add(new() { Id = Guid.NewGuid(), UserSub = student, Hold = hold, DisplayName = "Anna" });
        await db.SaveChangesAsync();
        http = new HttpClient(github) { BaseAddress = new Uri("https://api.github.com/") };
        api = new(http, new EphemeralDataProtectionProvider());
        var credentials = await api.BindOrganizationAsync("school", "github_pat_TESTONLY", 9, teacher, default);
        var assignment = Value<QuestView>(await As(new QuestsController(db, new(db)), teacher)
            .Create(new(hold.Id, "Git-øvelse", "Aflever", "individual", true, null), default));
        var initial = Value<SubmissionView>(await Student().Start(new(assignment.Id, null), default));
        draft = Value<SubmissionView>(await Student().SaveDraft(initial.Id, new(initial.Version, "Min aflevering", []), default));

        var binding = new ClassroomOrganizationBinding
        {
            Id = Guid.NewGuid(), HoldId = hold.Id, OrganizationId = credentials.OrganizationId, Login = credentials.Login,
            TeacherSub = teacher, TeacherGitHubId = credentials.TeacherGitHubId, ProtectedToken = credentials.ProtectedToken
        };
        db.ClassroomAssignments.Add(new()
        {
            QuestId = assignment.Id, Binding = binding, Slug = "git-oevelse", InviteToken = "fixture", IsPrivate = true
        });
        db.ClassroomEnrollments.Add(new()
        {
            Id = Guid.NewGuid(), QuestId = assignment.Id, GitHubId = 7, UserSub = student, Status = "active",
            Workspace = new()
            {
                Id = Guid.NewGuid(), QuestId = assignment.Id, CreatedBySub = student,
                OwnerKey = (await db.QuestSubmissions.SingleAsync(s => s.Id == draft.Id)).OwnerKey,
                RepositoryId = 25, RepositoryName = "quest-a", IsPrivate = true, SubmissionId = draft.Id,
                Url = "https://github.com/school/quest-a", FullName = "school/quest-a", CreatedAtUtc = DateTimeOffset.UtcNow
            }
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    public async Task DisposeAsync()
    {
        http.Dispose();
        await db.DisposeAsync();
        await connection.DisposeAsync();
    }

    [Fact]
    public async Task Resubmitting_captures_new_HEAD_without_changing_the_previous_revision()
    {
        github.Head = FirstSha;
        var first = Value<SubmissionView>(await Student().Submit(draft.Id, new(draft.Version), default));
        var old = Assert.Single(first.Revisions);
        Assert.Equal(CommitBase + FirstSha, old.GitHubCommitUrl);
        Assert.Equal("captured", old.GitHubCaptureStatus);
        Assert.Equal("submitted", first.State);
        var returned = Value<SubmissionView>(await As(new SubmissionsController(db, new(db), api), teacher)
            .Feedback(first.Id, new(old.Id, first.Version, "Ret testen", null, "changes-requested", []), default));
        var changes = Value<SubmissionView>(await Student().SaveDraft(first.Id, new(returned.Version, "Rettet aflevering", []), default));
        github.Head = SecondSha;
        var second = Value<SubmissionView>(await Student().Submit(first.Id, new(changes.Version), default));
        Assert.Equal("submitted", second.State);
        Assert.Equal([CommitBase + FirstSha, CommitBase + SecondSha], second.Revisions.Select(r => r.GitHubCommitUrl));
        var saved = await db.SubmissionRevisions.AsNoTracking().Where(r => r.SubmissionId == first.Id).OrderBy(r => r.Number).ToArrayAsync();
        Assert.Equal([CommitBase + FirstSha, CommitBase + SecondSha], saved.Select(r => r.GitHubCommitUrl));
        Assert.Equal(old.SubmittedAtUtc, saved[0].SubmittedAtUtc);
        Assert.All(saved, r => Assert.Equal("captured", r.GitHubCaptureStatus));
        Assert.Equal(2, github.HeadCalls);
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, "empty")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "unavailable")]
    public async Task Empty_or_failed_remote_preserves_submission_text_participants_and_submission_time(HttpStatusCode status, string captureStatus)
    {
        github.Status = status;
        var started = DateTimeOffset.UtcNow;
        var submitted = Value<SubmissionView>(await Student().Submit(draft.Id, new(draft.Version), default));
        Assert.Equal("submitted", submitted.State);
        var view = Assert.Single(submitted.Revisions);
        Assert.Equal(student, Assert.Single(view.Participants).UserSub);
        var revision = await db.SubmissionRevisions.AsNoTracking().SingleAsync(r => r.Id == view.Id);
        Assert.Equal("Min aflevering", revision.Text);
        Assert.Null(revision.GitHubCommitUrl);
        Assert.Equal(captureStatus, revision.GitHubCaptureStatus);
        Assert.Equal(captureStatus, view.GitHubCaptureStatus);
        Assert.InRange(revision.SubmittedAtUtc, started, github.RequestedAt);
        Assert.Equal(1, github.HeadCalls);
    }

    [Fact]
    public async Task Inactive_enrollment_preserves_the_regular_submission_without_fetching_private_HEAD()
    {
        await db.ClassroomEnrollments.ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, "pending"));
        var response = Value<SubmissionView>(await Student().Submit(draft.Id, new(draft.Version), default));
        var revision = Assert.Single(response.Revisions);
        Assert.Equal("submitted", response.State);
        Assert.Null(revision.GitHubCommitUrl);
        Assert.Null(revision.GitHubCaptureStatus);
        Assert.Equal(0, github.HeadCalls);
    }

    private SubmissionsController Student() => As(new SubmissionsController(db, new(db), api), student);
    private T As<T>(T controller, Guid sub) where T : ControllerBase
    {
        var claims = new List<Claim> { new("sub", sub.ToString()) };
        if (sub == teacher) claims.Add(new(ClaimTypes.Role, "Underviser"));
        controller.ControllerContext = new() { HttpContext = new DefaultHttpContext { User = new(new ClaimsIdentity(claims, "test")) } };
        return controller;
    }
    private static T Value<T>(IActionResult result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result).Value);

    private sealed class GitHubFixture : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public string Head { get; set; } = FirstSha;
        public int HeadCalls { get; private set; }
        public DateTimeOffset RequestedAt { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("github_pat_TESTONLY", request.Headers.Authorization?.Parameter);
            Assert.Equal("api.github.com", request.RequestUri!.Host);
            object body;
            switch (request.RequestUri.PathAndQuery)
            {
                case "/user/memberships/orgs/school":
                    body = new { user = new { id = 9, login = "teacher" }, organization = new { id = 13, login = "school" }, role = "member", state = "active" };
                    break;
                case "/repositories/25":
                    body = new { owner = new { id = 13, login = "school" }, id = 25, name = "quest-a", full_name = "school/quest-a", @private = true };
                    break;
                case "/repos/school/quest-a/commits?per_page=1":
                    HeadCalls++;
                    RequestedAt = DateTimeOffset.UtcNow;
                    if (Status != HttpStatusCode.OK) return Task.FromResult(new HttpResponseMessage(Status));
                    body = new[] { new { sha = Head } };
                    break;
                default: throw new InvalidOperationException(request.RequestUri.PathAndQuery);
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) });
        }
    }
}
