namespace Mercantec.Tech.Contracts;

public sealed record MyHoldCard(Guid HoldId, Guid ForloebId, string HoldName, string ForloebName,
    string? Description, DateTimeOffset CreatedAtUtc, int MemberCount, int UnlinkedMemberCount,
    HoldLectioBadge[] LectioSources, bool CanManage, bool IsFavorite, string? TemplateSlug = null, bool Archived = false);

public sealed record HoldLectioBadge(string Key, string? Name);
public sealed record RenameHold(string Name);
public sealed record SetHoldArchived([property: System.Text.Json.Serialization.JsonRequired] bool Archived);
public sealed record ConfirmHoldDeletion(string Name);
public sealed record UpdateHoldTemplate([property: System.Text.Json.Serialization.JsonRequired] string? TemplateSlug);
public sealed record HoldTemplateUpdateResult(int AddedGoals, bool CreatedDraft);
