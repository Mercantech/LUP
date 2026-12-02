using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Courses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/course-templates/{slug}/quests")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StandardQuestsController(AppDbContext db) : ControllerBase
{
    private bool CanManage => UserClaims.GetSub(User) is Guid sub && sub != Guid.Empty && UserClaims.IsTeacher(User);

    [HttpGet]
    public async Task<IActionResult> List(string slug, CancellationToken ct)
    {
        if (!CanManage) return Forbid();
        if (HoldTemplateSetup.Find(slug) is not { Kind: CourseKind.Hovedforlob } plan) return NotFound();
        var rows = await db.StandardQuests.AsNoTracking().Where(q => q.TemplateSlug == plan.Slug)
            .OrderBy(q => q.Title).ThenBy(q => q.Id)
            .Select(q => new StandardQuestView(q.Id, q.Title, q.Description, q.SubmissionMode, q.Kind, q.Required, q.Version))
            .ToArrayAsync(ct);
        return Ok(rows);
    }

    [HttpPost]
    public Task<IActionResult> Create(string slug, SaveStandardQuest input, CancellationToken ct) =>
        Save(slug, null, input, ct);

    [HttpPut("{id:guid}")]
    public Task<IActionResult> Update(string slug, Guid id, SaveStandardQuest input, CancellationToken ct) =>
        Save(slug, id, input, ct);

    private async Task<IActionResult> Save(string slug, Guid? id, SaveStandardQuest input, CancellationToken ct)
    {
        if (!CanManage) return Forbid();
        if (HoldTemplateSetup.Find(slug) is not { Kind: CourseKind.Hovedforlob } plan) return NotFound();
        if (!QuestDefinition.IsValid(input.Title, input.Description, input.SubmissionMode, input.Kind))
            return BadRequest(new { error = "invalid_quest" });

        StandardQuest quest;
        if (id is Guid questId)
        {
            var existing = await db.StandardQuests.SingleOrDefaultAsync(q => q.Id == questId && q.TemplateSlug == plan.Slug, ct);
            if (existing is null) return NotFound();
            if (existing.Version != input.Version) return Conflict(new { error = "standard_quest_changed" });
            quest = existing;
            quest.Version++;
        }
        else
        {
            quest = new StandardQuest { Id = Guid.NewGuid(), TemplateSlug = plan.Slug };
            db.StandardQuests.Add(quest);
        }
        quest.Title = input.Title.Trim();
        quest.Description = input.Description;
        quest.SubmissionMode = input.SubmissionMode;
        quest.Kind = input.Kind;
        quest.Required = input.Required;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { error = "standard_quest_changed" }); }
        return Ok(new StandardQuestView(quest.Id, quest.Title, quest.Description, quest.SubmissionMode, quest.Kind, quest.Required, quest.Version));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(string slug, Guid id, [FromQuery] int version, CancellationToken ct)
    {
        if (!CanManage) return Forbid();
        if (HoldTemplateSetup.Find(slug) is not { Kind: CourseKind.Hovedforlob } plan) return NotFound();
        var quest = db.StandardQuests.Where(q => q.Id == id && q.TemplateSlug == plan.Slug);
        if (await quest.Where(q => q.Version == version).ExecuteDeleteAsync(ct) == 1) return NoContent();
        return await quest.AnyAsync(ct) ? Conflict(new { error = "standard_quest_changed" }) : NotFound();
    }
}
