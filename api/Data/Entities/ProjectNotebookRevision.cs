namespace Mercantec.Tech.Api.Data.Entities;

/// <summary>One committed project edit. Keep the text projection, even if a member leaves later.</summary>
public sealed class ProjectNotebookRevision
{
    public Guid PageId { get; set; }
    public long Revision { get; set; }
    public DateTimeOffset SavedAtUtc { get; set; }
    public string ContributorsJson { get; set; } = "[]";
    public string Text { get; set; } = "";
}
