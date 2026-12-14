using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Learning;

internal static class StandardQuestCopies
{
    internal static IQueryable<StandardQuestView> Catalog(IQueryable<StandardQuest> quests) => quests
        .OrderBy(q => q.Title).ThenBy(q => q.Id)
        .Select(q => new StandardQuestView(q.Id, q.Title, q.Description, q.SubmissionMode, q.Kind, q.Required, q.Version,
            q.Plans.OrderBy(p => p.TemplateSlug).Select(p => p.TemplateSlug).ToArray(), q.RewardXp, q.RewardGold, q.ProjectVideo));

    internal static LearningQuest Draft(Guid holdId, StandardQuest source)
    {
        var draft = QuestDefinition.Create(new SaveQuest(holdId, source.Title, source.Description, source.SubmissionMode,
            Published: false, DeadlineUtc: null, Kind: source.Kind, Required: source.Required,
            RewardXp: source.RewardXp, RewardGold: source.RewardGold, ProjectVideo: source.ProjectVideo));
        draft.StandardQuestId = source.Id;
        return draft;
    }
}
