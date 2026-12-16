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
    public string? LayoutJson { get; set; }
    public string? ExtrasJson { get; set; }
    public int DeploymentCount { get; set; } = 3;
    public bool ShowCommitMessages { get; set; } = true;
    public int ScheduleCount { get; set; } = 6;
}
