using System.Security.Cryptography;
using System.Text.Json;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Ctf;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Storage;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/ctf/workshop")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed partial class CtfWorkshopController(AppDbContext db, IDataProtectionProvider protection, IObjectStorage storage) : ControllerBase
{
    private bool Teacher => UserClaims.IsTeacher(User);
    private Guid? Subject => UserClaims.GetSub(User) is Guid id && id != Guid.Empty ? id : null;
    private IQueryable<CtfVersion> Current => db.CtfVersions.Where(v => v.Number == v.Challenge.CurrentNumber);
    private IQueryable<CtfVersion> Ready => Current.Where(v => v.LabVersionId == null ||
        db.CtfLabVersions.Any(l => l.Id == v.LabVersionId && l.State == "approved"));

    public static Task<bool> CanTestAsync(AppDbContext db, Guid versionId, Guid sub, CancellationToken ct) =>
        db.CtfVersions.AnyAsync(v => v.Id == versionId && v.Challenge.CurrentNumber == v.Number &&
            (v.AuthorSub == sub && v.State == "draft" || v.State == "review" && v.ReviewerSub == sub) &&
            (v.LabVersionId == null || db.CtfLabVersions.Any(l => l.Id == v.LabVersionId && l.State == "approved")), ct);

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (Subject is not Guid sub) return Unauthorized();
        var rows = await Current.AsNoTracking().Where(v => v.AuthorSub == sub ||
                Teacher && (v.State == "submitted" || v.State == "review") &&
                (v.LabVersionId == null || db.CtfLabVersions.Any(l => l.Id == v.LabVersionId && l.State == "approved")))
            .OrderByDescending(v => v.Challenge.UpdatedAtUtc)
            .Select(v => new CtfWorkshopRow(v.ChallengeId, v.Id, v.Number, v.Challenge.Revision, v.Title, v.Category,
                v.LabVersionId != null && !db.CtfLabVersions.Any(l => l.Id == v.LabVersionId && l.State == "approved")
                    ? db.CtfLabVersions.Any(l => l.Id == v.LabVersionId && l.State == "rejected") ? "lab-rejected" : "technical"
                    : v.State,
                v.Challenge.UpdatedAtUtc, v.AuthorSub == sub, v.ReviewerSub == sub)).ToArrayAsync(ct);
        // Keep the queue a projection. Taking a review is the only way to see its answers.
        return Ok(new CtfWorkshopIndex(rows.Where(r => r.Mine).ToArray(), rows.Where(r => !r.Mine).ToArray()));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Detail(Guid id, CancellationToken ct)
    {
        if (Subject is not Guid sub) return Unauthorized();
        var version = await Current.Include(v => v.Challenge).AsNoTracking()
            .SingleOrDefaultAsync(v => v.ChallengeId == id &&
                (v.AuthorSub == sub || Teacher && v.State == "review" && v.ReviewerSub == sub), ct);
        if (version == null) return NotFound();
        return await ViewVersion(version, sub, ct);
    }

    private async Task<IActionResult> ViewVersion(CtfVersion v, Guid sub, CancellationToken ct)
    {
        var mine = v.AuthorSub == sub;
        var state = v.State;
        if (v.LabVersionId is Guid lab)
        {
            var labState = await db.CtfLabVersions.Where(l => l.Id == lab).Select(l => l.State).SingleOrDefaultAsync(ct);
            if (labState != "approved") state = labState == "rejected" ? "lab-rejected" : "technical";
        }
        var row = new CtfWorkshopRow(v.ChallengeId, v.Id, v.Number, v.Challenge.Revision, v.Title, v.Category, state,
            v.Challenge.UpdatedAtUtc, mine, v.ReviewerSub == sub);
        var draft = new CtfWorkshopDraft
        {
            Revision = row.Revision, Title = v.Title, Category = v.Category, Description = v.Description,
            Code = v.Code, Hint = v.Hint, Link = v.Link, AssetIds = JsonSerializer.Deserialize<List<Guid>>(v.AssetsJson)!,
            StartPoints = v.StartPoints, MinPoints = v.MinPoints, Drop = v.Drop, Template = v.Template,
            FlagCount = v.FlagCount, Dynamic = v.Dynamic, Flags = JsonSerializer.Deserialize<List<string>>(v.FlagsJson)!,
            LabVersionId = v.LabVersionId, LabWeb = v.LabWeb, LabTerminal = v.LabTerminal
        };
        var history = await db.CtfVersions.AsNoTracking().Where(x => x.ChallengeId == v.ChallengeId &&
                x.DecidedAtUtc != null).OrderByDescending(x => x.Number)
            .Select(x => new CtfWorkshopHistory(x.Number, x.State, x.DecidedAtUtc!.Value, x.Feedback,
                db.ProfileNames.Where(p => p.UserSub == x.ReviewerSub).Select(p => p.DisplayName).FirstOrDefault()))
            .ToArrayAsync(ct);
        var rendered = CtfWorkshopContent.Render(v, sub);
        var verified = v.TesterSub == sub ? JsonSerializer.Deserialize<int[]>(v.VerifiedJson)! : [];
        var canTest = state == "draft" && mine || state == "review" && !mine && Teacher && v.ReviewerSub == sub;
        CtfWorkshopContent.BindBrowser(HttpContext, sub, protection);
        var files = await CtfWorkshopContent.Materials(db, v.Id, sub, ct, sub, protection, true);
        return Ok(new CtfWorkshopDetail(row, draft, files, rendered.Description, rendered.Code, rendered.Flags,
            verified, history, canTest));
    }

    [HttpPost]
    public Task<IActionResult> Create(CtfWorkshopDraft draft, CancellationToken ct) => Save(null, draft, ct);

    [HttpPut("{id:guid}")]
    public Task<IActionResult> Update(Guid id, CtfWorkshopDraft draft, CancellationToken ct) => Save(id, draft, ct);

    private async Task<IActionResult> Save(Guid? id, CtfWorkshopDraft draft, CancellationToken ct)
    {
        if (Subject is not Guid sub) return Unauthorized();
        var previous = id == null ? null : await Current.Include(v => v.Challenge)
            .SingleOrDefaultAsync(v => v.ChallengeId == id && v.AuthorSub == sub, ct);
        if (id.HasValue && previous == null) return NotFound();
        var challenge = previous?.Challenge ?? new CtfWorkshopChallenge { Id = Guid.NewGuid(), AuthorSub = sub };
        if (draft.Revision != challenge.Revision) return Changed();
        if (previous is { State: "submitted" or "review" } &&
            (previous.LabVersionId == null || await Ready.AnyAsync(x => x.Id == previous.Id, ct))) return Changed();
        if (await ValidateDraft(draft, sub, ct) is string failure) return Invalid(failure);

        var version = new CtfVersion
        {
            Id = Guid.NewGuid(), Challenge = challenge, ChallengeId = challenge.Id, Number = ++challenge.CurrentNumber,
            AuthorSub = sub, CreatedAtUtc = DateTime.UtcNow, Title = draft.Title.Trim(), Category = draft.Category.Trim(),
            Description = draft.Description, Hint = draft.Hint, Code = draft.Code, Link = draft.Link.Trim(),
            StartPoints = draft.StartPoints, MinPoints = draft.Drop == 0 ? draft.StartPoints : draft.MinPoints, Drop = draft.Drop,
            Dynamic = draft.Dynamic, FlagCount = draft.Dynamic ? draft.FlagCount : draft.Flags.Count,
            Template = draft.Dynamic ? draft.Template : "sum",
            LabVersionId = draft.LabVersionId, LabWeb = draft.LabVersionId == null || draft.LabWeb,
            LabTerminal = draft.LabVersionId != null && draft.LabTerminal,
            AssetsJson = JsonSerializer.Serialize(draft.AssetIds),
            FlagsJson = JsonSerializer.Serialize(draft.Dynamic ? Array.Empty<string>() : draft.Flags.Select(f => f.Trim()).ToArray())
        };
        version.ContentHash = HashContent(version);
        if (previous != null && previous.ContentHash == version.ContentHash)
        {
            // Metadata-only edits preserve the exact variant and the named tester's proof.
            version.Seed = previous.Seed;
            version.TesterSub = previous.TesterSub;
            version.VerifiedJson = previous.VerifiedJson;
            version.TestedAtUtc = previous.TestedAtUtc;
        }
        else version.Seed = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        db.CtfVersions.Add(version);
        return await Persist(version, sub, ct);
    }

    private static string HashContent(CtfVersion v) => Convert.ToHexString(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(new { v.Description, v.Hint, v.Code, v.Link, v.LabVersionId, v.LabWeb,
            v.LabTerminal, v.Dynamic, v.Template, v.FlagsJson, v.FlagCount, v.AssetsJson })));

    private async Task<string?> ValidateDraft(CtfWorkshopDraft d, Guid sub, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(d.Title) || d.Title.Length > 150 || d.Title.Any(char.IsControl) ||
            d.Category.Length > 64 || d.Category.Any(char.IsControl)) return "Skriv en titel på højst 150 tegn og en kategori på højst 64 tegn.";
        if (d.Description.Length > 20000 || d.Code.Length > 50000 || d.Hint.Length > 5000) return "Forkort beskrivelsen, koden eller hintet.";
        if (!string.IsNullOrWhiteSpace(d.Link) && (d.Link.Length > 2048 || !Uri.TryCreate(d.Link.Trim(), UriKind.Absolute, out var u)
            || u.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(u.UserInfo) || d.Link.Any(char.IsControl)))
            return "Brug en fuld webadresse med https:// eller http://.";
        if (d.StartPoints < 1 || d.Drop < 0 || d.Drop > 0 && (d.MinPoints < 1 || d.MinPoints > d.StartPoints))
            return "Startpoint og mindsteværdi skal være positive. Mindsteværdien må ikke overstige startpoint.";
        if (d.Dynamic)
        {
            if (d.Template is not ("sum" or "code" or "csv" or "lab") || d.Template == "lab" && d.LabVersionId == null ||
                d.FlagCount is < 1 or > 20) return "Vælg en skabelon og mellem 1 og 20 flag.";
        }
        else if (d.Flags.Count is < 1 or > 20 || d.Flags.Any(f => f is null || f.Length > 256 || f.Any(char.IsControl)))
            return "Brug mellem 1 og 20 flag med højst 256 tegn hver.";
        if (d.LabVersionId is Guid lab && (!d.LabWeb && !d.LabTerminal ||
            !await db.CtfLabVersions.AnyAsync(l => l.Id == lab && (l.State == "approved" || l.OwnerSub == sub), ct)))
            return "Vælg et tilgængeligt miljø og mindst én adgangsform.";
        if (d.AssetIds.Count > 20 || d.AssetIds.Count != 0 &&
            await db.CtfWorkshopAssets.CountAsync(a => a.AuthorSub == sub && d.AssetIds.Contains(a.Id), ct) != d.AssetIds.Count)
            return "Kontrollér de vedhæftede filer. Du kan vælge op til 20 forskellige filer.";
        return null;
    }

    private static string? CheckReady(CtfVersion v)
    {
        if (string.IsNullOrWhiteSpace(v.Category) || string.IsNullOrWhiteSpace(v.Description))
            return "Angiv kategori og beskrivelse før indsendelse.";
        var flags = JsonSerializer.Deserialize<string[]>(v.FlagsJson)!;
        if (!v.Dynamic && (flags.Any(string.IsNullOrWhiteSpace) || flags.Distinct().Count() != v.FlagCount))
            return "Skriv et unikt svar i hvert flagfelt, og gem kladden.";
        return null;
    }

    private async Task<IActionResult> Persist(CtfVersion version, Guid sub, CancellationToken ct)
    {
        version.Challenge.Revision++;
        version.Challenge.UpdatedAtUtc = DateTime.UtcNow;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Changed(); }
        catch (DbUpdateException e) when (e.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { return Changed(); }
        return await ViewVersion(version, sub, ct);
    }

    private ConflictObjectResult Changed() => Conflict(new { error = "Opgaven er ændret. Hent den seneste version, før du fortsætter." });
    private BadRequestObjectResult Invalid(string message) => BadRequest(new { error = message });
}
