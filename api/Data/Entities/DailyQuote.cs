namespace Mercantec.Tech.Api.Data.Entities;

public sealed class DailyQuote
{
    public Guid Id { get; set; }
    public Guid SubmittedBySub { get; init; }
    public string? SubmittedByName { get; init; }
    public required string Text { get; init; }
    public string? Source { get; init; }
    public DateTime CreatedUtc { get; init; }
    public DateOnly? Day { get; set; }
    public bool Dismissed { get; set; }
}
