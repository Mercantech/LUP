namespace Mercantec.Tech.Api.Data.Entities;

// A member page survives roster changes. Empty days are represented by the calendar
// and acquire storage only on first save, independently of the shared Yjs document.
public sealed class ProjectLogEntry
{
    public Guid PageId { get; set; }
    public DateOnly Day { get; set; }
    public Guid AuthorSub { get; set; }
    public string Text { get; set; } = "";
    public int Version { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public Guid? QuestId { get; set; }
}
