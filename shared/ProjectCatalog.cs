namespace Mercantec.Tech.Contracts;

// A GitHub repository may be public while its project page, roster and media remain private in LUP.
public sealed record ProjectCatalogItem(
    string Kind, string Title, string? Description, string? GroupName, string? Subject,
    string? HoldName, string? Path, string? RepositoryUrl, bool IsPublic, DateTimeOffset? CreatedAtUtc,
    Guid? CoverId = null, bool HasVideo = false, string? CoverUrl = null);
