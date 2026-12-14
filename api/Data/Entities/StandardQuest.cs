using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Data.Entities;

public sealed class StandardQuest
{
    public Guid Id { get; set; }
    public ICollection<StandardQuestPlan> Plans { get; set; } = new List<StandardQuestPlan>();
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public bool ProjectVideo { get; set; }
    public string SubmissionMode { get; set; } = "individual";
    public string Kind { get; set; } = "main";
    public bool Required { get; set; } = true;
    public int RewardXp { get; set; } = QuestRewards.XpOnApproval;
    public int RewardGold { get; set; } = QuestRewards.GoldOnApproval;
    public int Version { get; set; } = 1;
}

public sealed class StandardQuestPlan
{
    public Guid StandardQuestId { get; set; }
    public string TemplateSlug { get; set; } = "";
}
