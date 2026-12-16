namespace Mercantec.Tech.Api.Data.Entities;

public sealed class OlcScreenState
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string Theme { get; set; }
    public long Revision { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public DateTime LastSeenUtc { get; set; }
}
