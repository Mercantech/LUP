namespace Mercantec.Tech.Api.Data.Entities;

public sealed class ArcadeSnakeRun
{
    public Guid Id { get; set; }
    public Guid UserSub { get; set; }
    public long Seed { get; set; }
    public string RulesVersion { get; set; } = "";
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
    // Set when a verified completed round is published. Deleting the name also removes its scores.
    public Guid? PublishedProfileSub { get; set; }
    public int? Score { get; set; }
    public long? DurationMs { get; set; }
    public bool? Won { get; set; }
    public string? ReplayHash { get; set; }
}
