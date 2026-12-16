namespace Mercantec.Tech.Contracts;

// Only these three fields are shared with students and the code-protected display.
public sealed record DailyQuoteToday(DateOnly Day, string Text, string? Source);

public sealed record DailyQuoteEntry(Guid Id, string Text, string? Source, DateTimeOffset CreatedAt,
    DateOnly? Day, bool Dismissed, bool Mine, string? SubmittedBy,
    bool? InPool = null, string? ReferenceUrl = null);

public sealed record DailyQuoteBoard(DateOnly Today, bool CanChoose, DailyQuoteToday? Current,
    DailyQuoteEntry[] Entries, bool Automatic = false, Guid? AutomaticId = null, string? ReferenceUrl = null);

public sealed record DailyQuoteApproval(bool InPool);

public sealed record DailyQuoteInput(string Text, string? Source)
{
    public const int TextLimit = 140;
    public const int SourceLimit = 40;
    public const int MaxDaysAhead = 90;
    public const int MaxPending = 5;
}

public sealed record DailyQuoteSelection(DateOnly Day, Guid? ExpectedId);
