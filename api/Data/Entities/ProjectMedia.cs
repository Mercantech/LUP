namespace Mercantec.Tech.Api.Data.Entities;

// Keep the first receipt separate from the published version. Retries reuse its
// participants and time even after a worker crash or a membership change.
public sealed class ProjectMediaReceipt
{
    public Guid ProjectId { get; set; }
    public Guid UploadId { get; set; }
    public Guid FileAssetId { get; set; }
    public string Kind { get; set; } = "";
    public string Title { get; set; } = "";
    public string State { get; set; } = "received";
    public Guid UploadedBySub { get; set; }
    public string? TeacherName { get; set; }
    public DateTimeOffset ReceivedAtUtc { get; set; }
    public Guid? QuestId { get; set; }
    public string Hash { get; set; } = "";
    public string ParticipantsJson { get; set; } = "[]";
    public string RuleJson { get; set; } = "";
}

public sealed class ProjectMediaVersion
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid UploadId { get; set; }
    public Guid FileAssetId { get; set; }
    public FileAsset FileAsset { get; set; } = null!;
    public string Kind { get; set; } = "";
    public string Title { get; set; } = "";
    public int Version { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public Guid? QuestId { get; set; }
    public Guid? RevisionId { get; set; }
    public int RewardXp { get; set; }
    public int RewardGold { get; set; }
}
