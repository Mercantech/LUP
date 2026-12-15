using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Ctf;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Storage;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed class CtfWorkshopTests : IAsyncLifetime
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly Guid student = Guid.NewGuid(), teacher = Guid.NewGuid(), colleague = Guid.NewGuid();
    private readonly EphemeralDataProtectionProvider protection = new();
    private AppDbContext db = null!;

    public async Task InitializeAsync()
    {
        await connection.OpenAsync();
        db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync() { await db.DisposeAsync(); await connection.DisposeAsync(); }

    private CtfWorkshopController Api(Guid id, IObjectStorage? storage = null)
    {
        Claim[] claims = [new("sub", id.ToString()), new("role", id == teacher || id == colleague ? "Teacher" : "Student")];
        return new(db, protection, storage ?? new DisabledObjectStorage()) { ControllerContext = new() {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) }
        }};
    }

    private static CtfWorkshopDraft Draft() => new()
    {
        Title = "Saml brikkerne", Category = "Logik", Description = "Find begge brikker.", Flags = ["første", "anden"]
    };

    private static T Value<T>(IActionResult result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result).Value);
    private static CtfWorkshopDetail View(IActionResult result) => Value<CtfWorkshopDetail>(result);
    private static CtfWorkshopAction Act(CtfWorkshopDetail version, string? text = null) => new(version.Row.Revision, text);

    [Theory]
    [InlineData("ctf/review/id/source.zip", true)]
    [InlineData("CTF-PRIVATE/id", true)]
    [InlineData("folder\\ctf-private\\id", true)]
    [InlineData("files/ctf-opgave.zip", false)]
    public void Workshop_materials_and_lab_sources_have_private_keys(string key, bool expected) =>
        Assert.Equal(expected, NotionMediaPolicy.IsPrivateKey(key));

    [Fact]
    public async Task Review_queue_hides_answers_and_takeover_needs_own_complete_proof()
    {
        var author = Api(student);
        var draft = View(await author.Create(Draft(), default));
        var id = draft.Row.ChallengeId;
        Assert.Empty(Value<CtfWorkshopIndex>(await Api(teacher).Index(default)).Queue);
        var pending = View(await author.Submit(id, Act(draft), default));
        var queue = Value<CtfWorkshopIndex>(await Api(teacher).Index(default)).Queue;
        Assert.Equal("submitted", Assert.Single(queue).State);
        Assert.DoesNotContain("første", JsonSerializer.Serialize(queue));
        Assert.IsType<ForbidResult>(await author.Take(id, Act(pending), default));
        Assert.IsType<NotFoundResult>(await Api(teacher).Detail(id, default));
        var taken = View(await Api(teacher).Take(id, Act(pending), default));
        Assert.IsType<ConflictObjectResult>(await Api(colleague).Take(id, Act(pending), default));
        var partialTest = View(await Api(teacher).Check(id, Act(taken, "første"), default));
        Assert.IsType<BadRequestObjectResult>(await Api(teacher).Approve(id, Act(partialTest), default));
        var review = View(await Api(colleague).Take(id, Act(partialTest), default));
        Assert.Empty(review.Verified);
        Assert.IsType<NotFoundResult>(await Api(teacher).Detail(id, default));
        Assert.IsType<BadRequestObjectResult>(await Api(colleague).Check(id, Act(review, "forkert"), default));
        var first = View(await Api(colleague).Check(id, Act(review, "anden"), default));
        Assert.IsType<BadRequestObjectResult>(await Api(colleague).Check(id, Act(first, "anden"), default));
        Assert.IsType<BadRequestObjectResult>(await Api(colleague).Approve(id, Act(first), default));
        var all = View(await Api(colleague).Check(id, Act(first, "første"), default));
        var approved = View(await Api(colleague).Approve(id, Act(all, "Flot arbejde"), default));
        Assert.Equal("approved", approved.Row.State);
        Assert.Equal("Flot arbejde", Assert.Single(approved.History).Feedback);
        Assert.True(await db.CtfVersions.AnyAsync(v => v.Id == approved.Row.VersionId && v.Approved));
        Assert.Equal(2, await db.CtfExclusions.CountAsync(x => x.ChallengeId == id));
    }

    [Fact]
    public async Task Return_and_resubmission_keep_feedback_and_private_LUP_notices()
    {
        var draft = View(await Api(student).Create(Draft(), default));
        var id = draft.Row.ChallengeId;
        var pending = View(await Api(student).Submit(id, Act(draft), default));
        var taken = View(await Api(teacher).Take(id, Act(pending), default));
        Assert.IsType<BadRequestObjectResult>(await Api(teacher).Return(id, Act(taken), default));
        var returned = View(await Api(teacher).Return(id, Act(taken, "Skriv et hint"), default));
        ActionCenterController Center(Guid subject, bool enabled = true)
        {
            var center = new ActionCenterController(db, new(db), new CtfAvailability(enabled)) { ControllerContext = Api(subject).ControllerContext };
            center.Request.Headers["X-Lup-Ctf-Notices"] = "1";
            return center;
        }
        var disabled = Center(student, false);
        Assert.Empty(Value<ActionCenterSnapshot>(await disabled.Get(null, default, 2)).Items);
        var own = Center(student);
        var other = Center(Guid.NewGuid());
        var item = Assert.Single(Value<ActionCenterSnapshot>(await own.Get(null, default, 2)).Items);
        Assert.Equal("ctf-review", item.Kind);
        Assert.Equal("important", item.Severity);
        Assert.Equal(id, item.TargetId);
        Assert.Equal(draft.Row.VersionId, item.ResourceId);
        Assert.Empty(Value<ActionCenterSnapshot>(await other.Get(null, default, 2)).Items);
        var receipt = new ActionCenterReadRequest([new(item.Kind, item.ResourceId)]);
        await disabled.Read(receipt, default);
        await other.Read(receipt, default);
        Assert.Single(Value<ActionCenterSnapshot>(await own.Get(null, default, 2)).Items);
        await own.Read(receipt, default);
        Assert.Empty(Value<ActionCenterSnapshot>(await own.Get(null, default, 2)).Items);
        returned.Draft.Hint = "Se efter farverne.";
        var revised = View(await Api(student).Update(id, returned.Draft, default));
        Assert.Equal(2, revised.Row.Number);
        Assert.Equal("Skriv et hint", Assert.Single(revised.History).Feedback);
        var again = View(await Api(student).Submit(id, Act(revised), default));
        var next = View(await Api(colleague).Take(id, Act(again), default));
        Assert.Equal("Skriv et hint", Assert.Single(next.History).Feedback);
        Assert.Empty(next.Verified);
    }

    [Fact]
    public async Task Teacher_self_test_follows_content_and_published_versions_stay_immutable()
    {
        var api = Api(teacher);
        var draft = Draft();
        draft.Dynamic = true;
        draft.Template = "code";
        draft.FlagCount = 1;
        var created = View(await api.Create(draft, default));
        var id = created.Row.ChallengeId;
        Assert.IsType<BadRequestObjectResult>(await api.Approve(id, Act(created), default));
        var tested = View(await api.Check(id, Act(created, created.Answers[0]), default));
        var approved = View(await api.Approve(id, Act(tested), default));
        approved.Draft.Title = "Ny titel";
        approved.Draft.Category = "Tal";
        approved.Draft.StartPoints = 300;
        var revised = View(await api.Update(id, approved.Draft, default));
        Assert.Equal(approved.Answers, revised.Answers);
        Assert.Equal(approved.Verified, revised.Verified);
        Assert.True(await db.CtfVersions.AnyAsync(v => v.Id == approved.Row.VersionId && v.Approved));
        var latest = View(await api.Approve(id, Act(revised), default));
        Assert.Equal(latest.Row.VersionId, (await db.CtfVersions.SingleAsync(v => v.Approved)).Id);
        Assert.Equal(draft.Title, (await db.CtfVersions.SingleAsync(v => v.Id == approved.Row.VersionId)).Title);
        latest.Draft.Hint = "En lille hjælp";
        var changed = View(await api.Update(id, latest.Draft, default));
        Assert.Empty(changed.Verified);
        Assert.IsType<BadRequestObjectResult>(await api.Approve(id, Act(changed), default));
    }

    [Fact]
    public async Task Pending_environment_blocks_review_until_technical_approval_and_requires_a_real_test_start()
    {
        var lab = new CtfLabVersion { OwnerSub = student, Title = "Tal" };
        db.CtfLabVersions.Add(lab);
        await db.SaveChangesAsync();
        var draft = Draft();
        draft.LabVersionId = lab.Id;
        draft.Dynamic = true;
        draft.Template = "lab";
        var created = View(await Api(student).Create(draft, default));
        var id = created.Row.ChallengeId;
        var pending = View(await Api(student).Submit(id, Act(created), default));
        Assert.Equal("technical", pending.Row.State);
        Assert.Empty(Value<CtfWorkshopIndex>(await Api(teacher).Index(default)).Queue);
        Assert.IsType<NotFoundResult>(await Api(teacher).Take(id, Act(pending), default));
        lab.State = "approved";
        await db.SaveChangesAsync();
        var review = View(await Api(teacher).Take(id, Act(pending), default));
        Assert.True(await CtfWorkshopController.CanTestAsync(db, review.Row.VersionId, teacher, default));
        Assert.False(await CtfWorkshopController.CanTestAsync(db, review.Row.VersionId, colleague, default));
        var solution = Act(review, review.Answers[0]);
        Assert.IsType<BadRequestObjectResult>(await Api(teacher).Check(id, solution, default));
        db.CtfLabSessions.Add(new() { Kind = "review", OwnerId = teacher, ActivityId = review.Row.VersionId,
            LabVersionId = lab.Id, StartedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();
        Assert.Single(View(await Api(teacher).Check(id, solution, default)).Verified);
    }

    private sealed class TestStorage : IObjectStorage
    {
        public bool IsConfigured => true;
        public string Bucket => "test";
        private readonly Dictionary<string, byte[]> files = [];
        public async Task<ObjectPutResult> PutAsync(string key, Stream content, string contentType, CancellationToken ct)
        {
            Assert.True(NotionMediaPolicy.IsPrivateKey(key));
            using var bytes = new MemoryStream();
            await content.CopyToAsync(bytes, ct);
            files[key] = bytes.ToArray();
            return new(key, Bucket, contentType, bytes.Length);
        }
        public Task<ObjectGetResult?> GetAsync(string key, CancellationToken ct) =>
            Task.FromResult<ObjectGetResult?>(files.TryGetValue(key, out var bytes)
                ? new(new MemoryStream(bytes), "application/octet-stream", bytes.Length) : null);
        public Task<Uri?> GetPresignedGetUrlAsync(string key, TimeSpan expiry, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    [Fact]
    public async Task Only_owner_attaches_files_and_previous_reviewer_loses_download_on_takeover()
    {
        var storage = new TestStorage();
        var author = Api(student, storage);
        var data = Encoding.UTF8.GetBytes("Saml brikkerne");
        FormFile File(string name) => new(new MemoryStream(data), 0, data.Length, "file", name);
        Assert.IsType<BadRequestObjectResult>(await author.Upload(File("billede.jpg"), default));
        var upload = Value<CtfWorkshopUpload>(await author.Upload(File("Brikker.txt"), default));
        var draft = Draft();
        draft.AssetIds = [upload.Id];
        Assert.IsType<BadRequestObjectResult>(await Api(teacher, storage).Create(draft, default));
        var saved = View(await author.Create(draft, default));
        var id = saved.Row.ChallengeId;
        var pending = View(await author.Submit(id, Act(saved), default));
        var reviewer = Api(teacher, storage);
        var taken = View(await reviewer.Take(id, Act(pending), default));
        var ticket = Assert.Single(taken.Materials).Url.Split("?ticket=")[1];
        var reader = Api(teacher, storage);
        reader.Request.Headers.Cookie = reviewer.Response.Headers.SetCookie.ToString().Split(';')[0];
        var file = Assert.IsType<FileStreamResult>(await reader.Material(ticket, default));
        Assert.Equal("Brikker.txt", file.FileDownloadName);
        using var stream = new StreamReader(file.FileStream);
        Assert.Equal("Saml brikkerne", await stream.ReadToEndAsync());
        View(await Api(colleague, storage).Take(id, Act(taken), default));
        Assert.IsType<NotFoundResult>(await reader.Material(ticket, default));
    }

    [Fact]
    public async Task Personalized_csv_is_stable_and_its_download_requires_the_matching_browser()
    {
        var author = Api(student);
        var draft = Draft();
        draft.Dynamic = true;
        draft.Template = "csv";
        draft.FlagCount = 3;
        var view = View(await author.Create(draft, default));
        var version = await db.CtfVersions.SingleAsync();
        Assert.Equal(view.Answers, CtfWorkshopContent.Render(version, student).Flags);
        Assert.NotEqual(view.Answers, CtfWorkshopContent.Render(version, teacher).Flags);
        Assert.Equal(3, view.Answers.Distinct().Count());
        var ticket = Assert.Single(view.Materials).Url.Split("?ticket=")[1];
        var reader = Api(student);
        Assert.IsType<UnauthorizedResult>(await reader.Material(ticket, default));
        reader.Request.Headers.Cookie = author.Response.Headers.SetCookie.ToString().Split(';')[0];
        var file = Assert.IsType<FileContentResult>(await reader.Material(ticket, default));
        var lines = Encoding.UTF8.GetString(file.FileContents).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var sums = lines.Skip(1).Select(line => line.Split(',')).GroupBy(pair => pair[0])
            .Select(group => $"LUP{{{group.Sum(pair => long.Parse(pair[1]))}}}").ToArray();
        Assert.Equal(view.Answers, sums);
        var next = View(await author.Update(view.Row.ChallengeId, view.Draft, default));
        Assert.NotEqual(view.Row.VersionId, next.Row.VersionId);
        Assert.IsType<NotFoundResult>(await reader.Material(ticket, default));
    }
}
