namespace Mercantec.Tech.Contracts;

public sealed record StandardQuestView(Guid Id, string Title, string Description, string SubmissionMode,
    string Kind, bool Required, int Version, string[]? PlanSlugs = null,
    int RewardXp = QuestRewards.XpOnApproval, int RewardGold = QuestRewards.GoldOnApproval, bool ProjectVideo = false);

public sealed record SaveStandardQuest(string Title, string Description, string SubmissionMode = "individual",
    string Kind = "main", bool Required = true, int Version = 0, string[]? PlanSlugs = null,
    int? RewardXp = null, int? RewardGold = null, bool ProjectVideo = false);

public sealed record HoldStandardQuestCatalog(string? PlanSlug, StandardQuestView[] Quests, Guid[] AddedQuestIds);
public sealed record AddStandardQuests(Guid[] QuestIds);
public sealed record AddedStandardQuests(int AddedCount);
