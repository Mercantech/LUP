namespace Mercantec.Tech.Contracts;

public sealed record SamspilProfile(Guid Subject, SamspilResult? Result);

public sealed record SamspilResult(string Code, int Length, DateTimeOffset CreatedAt)
{
    // X is the midpoint on an axis, including a completely balanced XXXX profile.
    public static bool IsValidCode(string? code) =>
        code is ['E' or 'I' or 'X', 'N' or 'S' or 'X', 'T' or 'F' or 'X', 'J' or 'P' or 'X'];
}
