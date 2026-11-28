namespace Mercantec.Tech.Api.Data.Entities;

public sealed class ClassroomRoster
{
    public Guid Id { get; set; }
    public Guid HoldId { get; set; }
    public string Name { get; set; } = "";
    public string MembersJson { get; set; } = "[]";
    public int MemberCount { get; set; }
    public int Version { get; set; }
}
