namespace Mercantec.Tech.Contracts;

public sealed record ProjectHold(Guid Id, string Name);
public sealed record ProjectQuestOption(Guid Id, string Title, bool Published);
public sealed record ProjectReceipt(Guid SubmissionId, int Revision, DateTimeOffset SubmittedAt);
public sealed record ProjectQuest(Guid Id, string Title, bool Published, ProjectReceipt[] Receipts);
public sealed record GameDesignProject(Guid WorkspaceId, string HoldName, bool CanManage, ProjectQuest[] Quests, ProjectQuestOption[] Options);
public sealed record SaveProjectQuests(Guid[] Previous, Guid[] Selected);
