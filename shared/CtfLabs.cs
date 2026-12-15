namespace Mercantec.Tech.Contracts;

public class CtfLabSettings
{
    public int LifetimeMinutes { get; set; } = 60;
    public int ExtensionMinutes { get; set; } = 30;
    public int WarningMinutes { get; set; } = 10;
    public int BackupMinutes { get; set; } = 1;
    public int CompetitionDays { get; set; } = 30;
    public int PracticeDays { get; set; } = 90;
    public int Capacity { get; set; } = 100;
}

public sealed record CtfLabInfo(Guid Id, string Title, string Description, string State,
    bool Mine, DateTime SubmittedUtc, string? GitHubCommit, string? ArchiveSha256,
    string[] Domains, string? Feedback, string? ImageDigest);

public sealed record CtfLabApproval(bool Approved, string Feedback, string? ImageDigest, string[] Domains);
public sealed record CtfLabWorkspace(Guid Id, string Title, string Scope, DateTime SavedUtc, DateTime? DeleteAfterUtc);
public sealed record CtfLabOverview(bool Configured, bool Uploads, CtfLabInfo[] Versions,
    CtfLabSettings? Settings, int Active, int Waiting, int Failures, CtfLabWorkspace[] Workspaces);
public sealed record CtfLabStatus(Guid? SessionId, string State, bool Configured, bool Web, bool Terminal,
    DateTime? ExpiresUtc, DateTime? DeadlineUtc, DateTime? SavedUtc, bool SaveFailed,
    int WarningMinutes, int ExtensionMinutes, int BackupMinutes, DateTime ServerUtc, bool Shared);
public sealed record CtfLabLink(string Url);
