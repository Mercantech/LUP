using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize]
[Route("api/standard-quests")]
[Route("api/course-templates/{slug}/quests")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StandardQuestsController(AppDbContext db) : ControllerBase
{
    private bool CanManage => UserClaims.GetSub(User) is Guid sub && sub != Guid.Empty && UserClaims.IsTeacher(User);

    private IQueryable<StandardQuest> ForPlan(string? slug) => slug is null
        ? db.StandardQuests
        : db.StandardQuests.Where(q => q.Plans.Any(plan => plan.TemplateSlug == slug));

    [HttpGet]
    public async Task<IActionResult> List([FromRoute] string? slug, CancellationToken ct)
    {
        if (!CanManage) return Forbid();
        var plan = HoldTemplateSetup.Find(slug);
        if (slug is not null && plan is null) return NotFound();
        var rows = await ForPlan(plan?.Slug).AsNoTracking()
            .OrderBy(q => q.Title).ThenBy(q => q.Id)
            .Select(q => new StandardQuestView(q.Id, q.Title, q.Description, q.SubmissionMode, q.Kind, q.Required, q.Version,
                q.Plans.OrderBy(p => p.TemplateSlug).Select(p => p.TemplateSlug).ToArray(), q.RewardXp, q.RewardGold))
            .ToArrayAsync(ct);
        return Ok(rows);
    }

    [HttpPost]
    public Task<IActionResult> Create([FromRoute] string? slug, SaveStandardQuest input, CancellationToken ct) =>
        Save(slug, null, input, ct);

    [HttpPut("{id:guid}")]
    public Task<IActionResult> Update([FromRoute] string? slug, Guid id, SaveStandardQuest input, CancellationToken ct) =>
        Save(slug, id, input, ct);

    private async Task<IActionResult> Save(string? slug, Guid? id, SaveStandardQuest input, CancellationToken ct)
    {
        if (!CanManage) return Forbid();
        var plan = HoldTemplateSetup.Find(slug);
        if (slug is not null && plan is null) return NotFound();
        if (!QuestDefinition.IsValid(input.Title, input.Description, input.SubmissionMode, input.Kind)
            || !QuestDefinition.ValidRewards(input.RewardXp, input.RewardGold))
            return BadRequest(new { error = "invalid_quest" });

        var requested = input.PlanSlugs ?? (id is null && plan is not null ? [plan.Slug] : null);
        var selected = requested?.Select(value => HoldTemplateSetup.Find(value)?.Slug).ToArray();
        if (selected is { Length: 0 } || selected?.Any(value => value is null) == true || (selected is null && id is null))
            return BadRequest(new { error = "invalid_standard_quest_plans" });

        StandardQuest quest;
        if (id is Guid questId)
        {
            var existing = await ForPlan(plan?.Slug).Include(q => q.Plans).SingleOrDefaultAsync(q => q.Id == questId, ct);
            if (existing is null) return NotFound();
            if (existing.Version != input.Version || (plan is not null && input.PlanSlugs is null && existing.Plans.Count > 1))
                return Conflict(new { error = "standard_quest_changed" });
            quest = existing;
            quest.Version++;
        }
        else
        {
            var defaults = QuestRewards.DefaultsFor(input.Kind);
            quest = new StandardQuest { Id = Guid.NewGuid(), RewardXp = defaults.Xp, RewardGold = defaults.Gold };
            db.StandardQuests.Add(quest);
        }

        if (selected is not null)
        {
            var selectedSlugs = selected.OfType<string>().ToHashSet(StringComparer.Ordinal);
            var previousSlugs = quest.Plans.Select(p => p.TemplateSlug).ToHashSet(StringComparer.Ordinal);
            foreach (var removed in quest.Plans.Where(p => !selectedSlugs.Contains(p.TemplateSlug)).ToArray())
                quest.Plans.Remove(removed);
            foreach (var added in selectedSlugs.Except(previousSlugs))
                quest.Plans.Add(new StandardQuestPlan { TemplateSlug = added });
        }
        quest.Title = input.Title.Trim();
        quest.Description = input.Description;
        quest.SubmissionMode = input.SubmissionMode;
        quest.Kind = input.Kind;
        quest.Required = input.Required;
        quest.RewardXp = input.RewardXp ?? quest.RewardXp;
        quest.RewardGold = input.RewardGold ?? quest.RewardGold;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { error = "standard_quest_changed" }); }
        return Ok(new StandardQuestView(quest.Id, quest.Title, quest.Description, quest.SubmissionMode, quest.Kind, quest.Required, quest.Version,
            quest.Plans.Select(p => p.TemplateSlug).Order(StringComparer.Ordinal).ToArray(), quest.RewardXp, quest.RewardGold));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete([FromRoute] string? slug, Guid id, [FromQuery] int version, CancellationToken ct)
    {
        if (!CanManage) return Forbid();
        var plan = HoldTemplateSetup.Find(slug);
        if (slug is not null && plan is null) return NotFound();
        var quest = ForPlan(plan?.Slug).Where(q => q.Id == id);
        if (await quest.Where(q => q.Version == version && (plan == null || q.Plans.Count == 1)).ExecuteDeleteAsync(ct) == 1)
            return NoContent();
        return await quest.AnyAsync(ct) ? Conflict(new { error = "standard_quest_changed" }) : NotFound();
    }
}
