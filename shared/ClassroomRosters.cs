namespace Mercantec.Tech.Contracts;

public sealed record ClassroomRosterSummary(Guid Id, string Name, int MemberCount);
public sealed record ClassroomRosterMember(string? Email, string? GitHubLogin, string? Name);
public sealed record ClassroomRosterDetail(Guid Id, string Name, ClassroomRosterMember[] Members, int Version);
public sealed record SaveClassroomRoster(string Name, string Csv, int Version = 0);
