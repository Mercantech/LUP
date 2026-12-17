namespace Mercantec.Tech.Contracts;

public sealed record LearningHold(Guid Id, string Name, bool CanManage);
public sealed record LearningMember(Guid Id, Guid? UserSub, string DisplayName);

public sealed record QuestRewardDto(Guid QuestId, string Title, int Gold, int Xp, DateTimeOffset AwardedAtUtc);
public sealed record QuestRewardOverviewDto(Guid UserSub, int Gold, long Xp, QuestRewardDto[] Pending, Guid[] ClaimedQuestIds);
public sealed record QuestRewardClaimDto(bool Claimed, QuestRewardOverviewDto Overview);

public static class QuestRewards
{
    // The fallback values for quests created before rewards could be configured.
    public const int XpOnApproval = 100;
    public const int GoldOnApproval = 20;

    public static (int Xp, int Gold) DefaultsFor(string kind) => kind switch
    {
        "side" => (40, 20),
        "daily" => (20, 10),
        _ => (125, 25)
    };
}

public sealed record QuestView(Guid Id, Guid HoldId, string Title, string Description, string SubmissionMode,
    bool Published, DateTimeOffset? DeadlineUtc, bool CanManage, string Kind = "main", Guid? GroupSetId = null, bool Required = true,
    QuestAudienceSettings? Audience = null, Guid? SeriesId = null, DateOnly? OccurrenceDate = null, Guid[]? AllowedGroupIds = null,
    int RewardXp = QuestRewards.XpOnApproval, int RewardGold = QuestRewards.GoldOnApproval, bool ProjectVideo = false, Guid[]? VideoGroupIds = null,
    string? ProjectRequirement = null, bool ProjectAutomationPaused = false, int? ProjectMinWords = null);
public sealed record SaveQuest(Guid HoldId, string Title, string Description, string SubmissionMode,
    bool Published, DateTimeOffset? DeadlineUtc, string Kind = "main", Guid? GroupSetId = null, bool Required = true,
    QuestAudienceSettings? Audience = null, int? RewardXp = null, int? RewardGold = null, bool ProjectVideo = false);
public sealed record QuestAudienceSettings(string Mode = "hold", Guid[]? MembershipIds = null, Guid[]? GroupIds = null);
public sealed record QuestRepeatPlan(DateOnly StartsOn, DateOnly EndsOn, string Frequency, TimeOnly DeadlineLocal);
public sealed record CreateQuestSeries(SaveQuest Quest, QuestRepeatPlan Repeat, Guid? SeriesId = null);
public sealed record QuestSeriesView(Guid SeriesId, QuestView[] Quests);
public sealed record LearningGroupView(Guid Id, Guid HoldId, string Name, int Version, LearningMember[] Members, Guid? GroupSetId = null);
public sealed record SaveLearningGroup(Guid HoldId, string? Name, Guid[] MembershipIds, int Version = 0, Guid? GroupSetId = null, Guid? RequestId = null, ChooseProjectRepository? Repository = null);
public sealed record SubmissionFileView(Guid Id, string OriginalName, string ContentType, long SizeBytes);
public sealed record SubmissionParticipantView(Guid MembershipId, Guid? UserSub, string DisplayName);
public sealed record SubmissionFeedbackView(Guid Id, Guid TeacherSub, Guid? FileAssetId, string Text,
    string? Decision, DateTimeOffset CreatedAtUtc, SubmissionFileView[] Attachments, bool AutomaticProjectVideo = false,
    bool AutomaticProjectQuest = false);
public sealed record SubmissionRevisionView(Guid Id, int Number, string Text, Guid SubmittedBySub,
    DateTimeOffset SubmittedAtUtc, SubmissionFileView[] Files, SubmissionParticipantView[] Participants,
    SubmissionFeedbackView[] Feedback, string? GitHubCommitUrl = null, string? GitHubCaptureStatus = null);
public sealed record SubmissionView(Guid Id, Guid QuestId, Guid? GroupId, string State, int Version,
    string DraftText, SubmissionFileView[] DraftFiles, SubmissionRevisionView[] Revisions, bool CanEdit, bool CanReview,
    string? ProjectRequirement = null);
public sealed record StartSubmission(Guid QuestId, Guid? GroupId);
public sealed record SaveSubmissionDraft(int Version, string Text, Guid[] FileIds);
public sealed record SubmitSubmission(int Version);
public sealed record ReviewSubmission(Guid RevisionId, int Version, string Text, Guid? FileAssetId,
    string? Decision, Guid[] AttachmentIds);
