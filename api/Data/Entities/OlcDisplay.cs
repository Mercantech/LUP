namespace Mercantec.Tech.Api.Data.Entities;

public sealed class OlcDisplay
{
    public int Id { get; set; }
    public required string Theme { get; set; }
    public bool ShowSchedule { get; set; }
    public bool ShowTeachers { get; set; }
    public bool ShowDeployments { get; set; }
    public string? Message { get; set; }
    public DateTimeOffset? MessageUntil { get; set; }
    public int PageSeconds { get; set; }
    public long Revision { get; set; }
}
