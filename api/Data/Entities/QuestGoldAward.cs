namespace Mercantec.Tech.Api.Data.Entities;

public sealed class QuestGoldAward
{
    public Guid QuestId { get; set; }
    public Guid UserSub { get; set; }
    public Guid FeedbackId { get; set; }
    public int Gold { get; set; }
    public int Xp { get; set; }
    public DateTimeOffset AwardedAtUtc { get; set; }
    // Snapshot when the quest was solved. Older, automatically paid awards have no title.
    public string? Title { get; set; }
    public DateTimeOffset? ClaimedAtUtc { get; set; }
}
