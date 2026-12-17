namespace Mercantec.Tech.Contracts;

public sealed record ProjectVideoRule(Guid QuestId, string Title, DateTimeOffset? DeadlineUtc, int RewardXp, int RewardGold,
    Guid? GroupSetId, Guid? CourseId, string? CourseTitle, string Audience, bool Published, bool Enabled);
public sealed record ProjectVideoSetting(ProjectVideoRule Rule, string[] Groups, bool Paused);
public sealed record SetProjectVideo(bool Enabled);
public sealed record ProjectMediaStatus(Guid UploadId, string Title, string State, DateTimeOffset ReceivedAtUtc, bool CanCancel);
public sealed record ProjectMediaParticipant(string DisplayName, bool PendingAccount, int Xp, int Gold, bool AlreadyRewarded);
public sealed record ProjectMediaItem(Guid FileAssetId, string Kind, string Title, int Version, string Uploader, DateTimeOffset ReceivedAtUtc,
    Guid? SubmissionId, Guid? RevisionId, ProjectVideoRule? Quest, string? Decision, DateTimeOffset? ApprovedAtUtc,
    ProjectMediaParticipant[] Participants, string[] Comments, Guid? ApprovalId = null, bool SubmittedByOthers = false);
public sealed record ProjectMediaView(bool CanUpload, ProjectVideoRule[] Rules, ProjectMediaItem[] Versions, ProjectMediaStatus[] Uploads, bool AutomationPaused = false,
    bool CanUploadImage = false, bool CanUploadVideo = false);
