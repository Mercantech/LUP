using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Services;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/daily-quotes")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class DailyQuotesController(AppDbContext db, TimeProvider clock) : ControllerBase
{
    private Guid UserId => UserClaims.GetSub(User) ?? Guid.Empty;
    private bool CanChoose => UserClaims.IsTeacher(User);

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        if (UserId == Guid.Empty) return Forbid();
        var user = UserId;
        var teacher = CanChoose;
        var today = DailyQuoteCalendar.Today(clock);
        var visible = db.DailyQuotes.AsNoTracking();
        if (!teacher) visible = visible.Where(q => q.SubmittedBySub == user);

        // Only cap history. A proposal waiting for moderation or scheduled for later must always be reachable.
        var open = visible.Where(q => !q.Dismissed && (q.InPool != null || q.Day == null || q.Day >= today));
        var history = visible.Where(q => q.Dismissed || (q.InPool == null && q.Day < today))
            .OrderByDescending(q => q.CreatedUtc).ThenBy(q => q.Id).Take(100);
        var entries = await open.Concat(history).OrderByDescending(q => q.CreatedUtc).ThenBy(q => q.Id)
            .Select(q => new DailyQuoteEntry(q.Id, q.Text, q.Source, DateTime.SpecifyKind(q.CreatedUtc, DateTimeKind.Utc),
                q.Day, q.Dismissed, q.SubmittedBySub == user, teacher ? q.SubmittedByName : null,
                q.InPool, q.ReferenceUrl))
            .ToArrayAsync(ct);
        var current = await DailyQuoteCalendar.CurrentAsync(db, today, ct);
        return Ok(new DailyQuoteBoard(today, teacher, current?.Quote, entries,
            current?.AutomaticId != null, teacher ? current?.AutomaticId : null, current?.ReferenceUrl));
    }

    [HttpPost, RequestSizeLimit(2048)]
    public async Task<IActionResult> Submit(DailyQuoteInput input, CancellationToken ct)
    {
        if (UserId == Guid.Empty) return Forbid();
        if (!ValidLine(input.Text, DailyQuoteInput.TextLimit) || string.IsNullOrWhiteSpace(input.Text))
            return BadRequest(new { error = $"Skriv et citat eller en besked på én linje med højst {DailyQuoteInput.TextLimit} tegn uden vinkelparenteser." });
        if (!ValidLine(input.Source, DailyQuoteInput.SourceLimit))
            return BadRequest(new { error = $"Kilden må være på højst {DailyQuoteInput.SourceLimit} tegn på én linje uden vinkelparenteser." });

        var text = NormalizeSpaces(input.Text);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockBoardAsync(ct);
        var pending = await db.DailyQuotes.Where(q => q.SubmittedBySub == UserId && !q.Dismissed && q.Day == null && q.InPool == null)
            .Select(q => q.Text).ToArrayAsync(ct);
        if (pending.Contains(text, StringComparer.OrdinalIgnoreCase))
            return Conflict(new { error = "Du har allerede sendt dette forslag." });
        if (!CanChoose && pending.Length >= DailyQuoteInput.MaxPending)
            return Conflict(new { error = $"Du har allerede {DailyQuoteInput.MaxPending} forslag, der afventer svar. Træk et forslag tilbage, eller vent på en underviser." });

        db.DailyQuotes.Add(new DailyQuote
        {
            Id = Guid.NewGuid(), Text = text,
            Source = string.IsNullOrWhiteSpace(input.Source) ? null : NormalizeSpaces(input.Source),
            SubmittedBySub = UserId, SubmittedByName = UserClaims.EditorName(User),
            CreatedUtc = clock.GetUtcNow().UtcDateTime
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await Get(ct);
    }

    [HttpPut("{id:guid}/pool"), RequestSizeLimit(512)]
    public async Task<IActionResult> SetApproval(Guid id, DailyQuoteApproval input, CancellationToken ct)
    {
        if (UserId == Guid.Empty || !CanChoose) return Forbid();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockBoardAsync(ct);
        var quote = await db.DailyQuotes.SingleOrDefaultAsync(q => q.Id == id, ct);
        if (quote is null) return Missing();
        if (quote.Dismissed || (quote.InPool == null && !input.InPool)) return Changed();

        if (input.InPool && quote.InPool != true)
        {
            var texts = await db.DailyQuotes.Where(q => q.InPool == true).Select(q => q.Text).ToArrayAsync(ct);
            if (texts.Contains(quote.Text, StringComparer.OrdinalIgnoreCase))
                return BadRequest(new { error = "Der er allerede et aktivt citat med den tekst i puljen." });
        }

        // Free the unique slot before the next read picks another quote. Never remove a manual date.
        if (!input.InPool && quote.LastAutomaticDay == DailyQuoteCalendar.Today(clock))
            quote.LastAutomaticDay = null;
        quote.InPool = input.InPool;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await Get(ct);
    }

    [HttpPut("{id:guid}/select"), RequestSizeLimit(512)]
    public async Task<IActionResult> Select(Guid id, DailyQuoteSelection input, CancellationToken ct)
    {
        if (UserId == Guid.Empty || !CanChoose) return Forbid();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockBoardAsync(ct);
        var today = DailyQuoteCalendar.Today(clock);
        if (input.Day < today || input.Day > today.AddDays(DailyQuoteInput.MaxDaysAhead))
            return BadRequest(new { error = $"Vælg en dato fra i dag og op til {DailyQuoteInput.MaxDaysAhead} dage frem." });

        var next = await db.DailyQuotes.SingleOrDefaultAsync(q => q.Id == id, ct);
        if (next is null) return Missing();
        if (next.Day != null || next.Dismissed || next.InPool == false) return Changed();
        var current = await db.DailyQuotes.SingleOrDefaultAsync(q => q.Day == input.Day, ct);
        if (current?.Id != input.ExpectedId) return Changed();

        if (current is not null)
        {
            // Release the unique day before assigning it. The transaction keeps the swap atomic.
            current.Day = null;
            await db.SaveChangesAsync(ct);
        }
        next.Day = input.Day;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await Get(ct);
    }

    [HttpDelete("{id:guid}/selection")]
    public async Task<IActionResult> Unselect(Guid id, CancellationToken ct)
    {
        if (UserId == Guid.Empty || !CanChoose) return Forbid();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockBoardAsync(ct);
        var quote = await db.DailyQuotes.SingleOrDefaultAsync(q => q.Id == id, ct);
        if (quote is null) return Missing();
        if (quote.Day is not { } day || day < DailyQuoteCalendar.Today(clock)) return Changed();
        quote.Day = null;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await Get(ct);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Remove(Guid id, CancellationToken ct)
    {
        if (UserId == Guid.Empty) return Forbid();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockBoardAsync(ct);
        var quote = await db.DailyQuotes.SingleOrDefaultAsync(q => q.Id == id, ct);
        if (quote is null || (!CanChoose && quote.SubmittedBySub != UserId)) return Missing();
        if (quote.Day != null || quote.Dismissed || quote.InPool != null) return Changed();
        if (CanChoose) quote.Dismissed = true;
        else db.DailyQuotes.Remove(quote);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await Get(ct);
    }

    private Task LockBoardAsync(CancellationToken ct) => DailyQuoteCalendar.LockAsync(db, ct);

    private IActionResult Missing() => NotFound(new { error = "Forslaget blev ikke fundet." });
    private IActionResult Changed() => Conflict(new { error = "Forslaget eller dagens valg er ændret. Hent listen igen." });

    private static bool ValidLine(string? value, int limit) => value is null || (value.Length <= limit &&
        !value.Any(c => char.IsControl(c) || c is '<' or '>' or '\u2028' or '\u2029'
            or (>= '\u202a' and <= '\u202e') or (>= '\u2066' and <= '\u2069')));

    private static string NormalizeSpaces(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
