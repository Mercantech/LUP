namespace Mercantec.Tech.Contracts;

// Deliberately keep authoring data, answer keys and user ids out of these player contracts.
public sealed record CtfMaterial(string Name, string Url, bool Image);
public sealed record CtfProfileInput(string Alias, bool Hidden);
public sealed record CtfHoldChoice(Guid Id, string Name);
public sealed record CtfTeamResult(Guid EventId, string Event, string Team, int Place, long Points);
public sealed record CtfMe(string? Alias, bool Hidden, bool IsTeacher, bool IsManager, long Points,
    int Solved, int TrainingCount, CtfHoldChoice[] Holds, CtfTeamResult[] Results);
public sealed record CtfIdentity(string Alias, string RealName);
public sealed record CtfBoardRow(int Place, string Name, long Points, int Solved, DateTime? LastScoreUtc,
    bool Mine, string[] Members);
public sealed record CtfBoard(string Title, bool Teams, bool Final, CtfBoardRow[] Rows);
public sealed record CtfTaskRow(Guid Id, string Title, string Category, int Points, int Found, int Total,
    int Awards, bool HasLab, bool Complete, int Earned, bool Declining);
public sealed record CtfTaskList(string Title, string? Team, DateTime? EndsAtUtc, CtfTaskRow[] Tasks);
public sealed record CtfTaskDetail(CtfTaskRow Task, Guid? EventId, string? Team, DateTime? EndsAtUtc,
    string Description, string Code, string Hint, string Link, string? Ineligible, CtfMaterial[] Materials);
public sealed record CtfAnswer(string Flag);
public sealed record CtfReceipt(bool Correct, string Message, CtfTaskRow Task);
