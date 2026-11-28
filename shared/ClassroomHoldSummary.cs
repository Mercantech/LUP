namespace Mercantec.Tech.Contracts;

public sealed record ClassroomHoldSummary(Guid HoldId, string Name, int AssignmentCount, int RepositoryCount,
    int StudentCount, int FailedCount);
