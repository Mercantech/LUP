namespace Mercantec.Tech.Api.Data.Entities;

public sealed class GitHubAccountProfile
{
    public Guid UserSub { get; set; }
    public long GitHubId { get; set; }
    public string? AuthLogin { get; set; }
    public string? AuthEmail { get; set; }
    public DateTimeOffset LinkedAtUtc { get; set; }
    public DateTimeOffset? LastUsedAtUtc { get; set; }
    public string? PublicProfileJson { get; set; }
    public DateTimeOffset? ProfileUpdatedAtUtc { get; set; }
    public DateTimeOffset? LastProfileAttemptAtUtc { get; set; }
}
