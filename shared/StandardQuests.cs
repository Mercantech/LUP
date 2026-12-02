namespace Mercantec.Tech.Contracts;

public sealed record StandardQuestView(Guid Id, string Title, string Description, string SubmissionMode,
    string Kind, bool Required, int Version);

public sealed record SaveStandardQuest(string Title, string Description, string SubmissionMode = "individual",
    string Kind = "main", bool Required = true, int Version = 0);
