using System.Text.Json;
using Mercantec.Tech.Api.Ctf;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

public sealed partial class CtfWorkshopController
{
    [HttpPost("{id:guid}/submit")]
    public async Task<IActionResult> Submit(Guid id, CtfWorkshopAction request, CancellationToken ct)
    {
        if (Subject is not Guid sub) return Unauthorized();
        var v = await Current.Include(x => x.Challenge)
            .SingleOrDefaultAsync(x => x.ChallengeId == id && x.AuthorSub == sub, ct);
        if (v == null) return NotFound();
        if (Teacher) return Invalid("Afprøv opgaven, og godkend den selv.");
        if (v.Challenge.Revision != request.Revision || v.State != "draft") return Changed();
        if (CheckReady(v) is string failure) return Invalid(failure);
        if (v.LabVersionId is Guid lab && !await db.CtfLabVersions.AnyAsync(l => l.Id == lab &&
                (l.State == "approved" || l.State == "pending" && l.OwnerSub == sub), ct))
            return Invalid("Vælg en gyldig miljøversion, før du indsender opgaven.");
        v.State = "submitted";
        return await Persist(v, sub, ct);
    }

    [HttpPost("{id:guid}/take")]
    public async Task<IActionResult> Take(Guid id, CtfWorkshopAction request, CancellationToken ct)
    {
        if (Subject is not Guid sub) return Unauthorized();
        if (!Teacher) return Forbid();
        var v = await Ready.Include(x => x.Challenge).SingleOrDefaultAsync(x => x.ChallengeId == id &&
            x.AuthorSub != sub && (x.State == "submitted" || x.State == "review"), ct);
        if (v == null) return NotFound();
        if (v.Challenge.Revision != request.Revision) return Changed();
        // Access to answers and the permanent exclusion are committed together before data is returned.
        if (!await db.CtfExclusions.AnyAsync(x => x.ChallengeId == id && x.UserSub == sub, ct))
            db.CtfExclusions.Add(new CtfExclusion { ChallengeId = id, UserSub = sub });
        v.State = "review";
        v.ReviewerSub = sub;
        return await Persist(v, sub, ct);
    }

    [HttpPost("{id:guid}/check")]
    public async Task<IActionResult> Check(Guid id, CtfWorkshopAction request, CancellationToken ct)
    {
        if (Subject is not Guid sub) return Unauthorized();
        var v = await Ready.Include(x => x.Challenge).SingleOrDefaultAsync(x => x.ChallengeId == id &&
            (x.AuthorSub == sub && x.State == "draft" || Teacher && x.ReviewerSub == sub && x.State == "review"), ct);
        if (v == null) return NotFound();
        if (v.Challenge.Revision != request.Revision) return Changed();
        if (CheckReady(v) is string failure) return Invalid(failure);
        if (v.LabVersionId is Guid lab && !await db.CtfLabSessions.AnyAsync(x => x.Kind == "review" &&
                x.ActivityId == v.Id && x.LabVersionId == lab && x.OwnerId == sub && x.StartedAtUtc != null, ct))
            return Invalid("Start opgaveversionens testmiljø, og afprøv opgaven der først.");
        var solution = CtfWorkshopContent.Render(v, sub);
        var index = Array.IndexOf(solution.Flags, request.Input?.Trim());
        if (index < 0) return Invalid("Flaget passer ikke til denne test. Tjek store og små bogstaver.");
        HashSet<int> verified = v.TesterSub == sub ? JsonSerializer.Deserialize<HashSet<int>>(v.VerifiedJson)! : [];
        if (!verified.Add(index)) return Invalid("Det flag er allerede verificeret.");
        v.TesterSub = sub;
        v.VerifiedJson = JsonSerializer.Serialize(verified.Order());
        v.TestedAtUtc = DateTime.UtcNow;
        return await Persist(v, sub, ct);
    }

    [HttpPost("{id:guid}/approve")]
    public Task<IActionResult> Approve(Guid id, CtfWorkshopAction request, CancellationToken ct) => Decide(id, request, true, ct);

    [HttpPost("{id:guid}/return")]
    public Task<IActionResult> Return(Guid id, CtfWorkshopAction request, CancellationToken ct) => Decide(id, request, false, ct);

    private async Task<IActionResult> Decide(Guid id, CtfWorkshopAction request, bool approve, CancellationToken ct)
    {
        if (Subject is not Guid sub) return Unauthorized();
        if (!Teacher) return Forbid();
        var v = await Ready.Include(x => x.Challenge).SingleOrDefaultAsync(x => x.ChallengeId == id &&
            (approve && x.AuthorSub == sub && x.State == "draft" ||
                x.AuthorSub != sub && x.State == "review" && x.ReviewerSub == sub), ct);
        if (v == null) return NotFound();
        if (v.Challenge.Revision != request.Revision) return Changed();
        if (request.Input?.Length > 4000 || !approve && string.IsNullOrWhiteSpace(request.Input))
            return Invalid("Beskriv, hvad eleven skal rette. Brug højst 4.000 tegn.");
        if (approve)
        {
            if (CheckReady(v) is string failure) return Invalid(failure);
            if (v.TesterSub != sub || v.TestedAtUtc == null || !JsonSerializer.Deserialize<HashSet<int>>(v.VerifiedJson)!
                    .SetEquals(Enumerable.Range(0, v.FlagCount)))
                return Invalid("Du skal selv verificere alle flag i denne version, før du kan godkende den.");
            // Existing events retain their version ids. Only this version can be selected in a new event.
            foreach (var old in await db.CtfVersions.Where(x => x.ChallengeId == id && x.Approved).ToListAsync(ct))
                old.Approved = false;
        }
        v.Approved = approve;
        v.State = approve ? "approved" : "returned";
        v.ReviewerSub = sub;
        v.Feedback = request.Input?.Trim() ?? "";
        v.DecidedAtUtc = DateTime.UtcNow;
        v.NoticeRead = sub == v.AuthorSub;
        return await Persist(v, sub, ct);
    }
}
