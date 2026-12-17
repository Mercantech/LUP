namespace Mercantec.Tech.Contracts;

public sealed record ProjectNotebookInfo(Guid NotebookId, Guid ProjectId, Guid HoldId, string ProjectTitle,
    bool CanEdit, bool CanComment, bool Archived, ProjectNotebookPage[] Pages);
public sealed record ProjectNotebookPage(Guid Id, string Title, Guid? MembershipId, bool FormerMember,
    bool IsMyPage, DateTimeOffset UpdatedAtUtc, long Revision, string? LastEditedByName);
public sealed record ProjectNotebookContributor(Guid? Sub, string Name, string? Role = null, string? Activity = null);
public sealed record ProjectNotebookChange(long Revision, DateTimeOffset SavedAtUtc, string[] Contributors, string? Activity = null);
public sealed record ProjectNotebookText(long Revision, string Text);
