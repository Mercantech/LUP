namespace Mercantec.Tech.Api.Data.Entities;

public sealed class StudentCvDraft
{
    public Guid UserSub { get; set; }
    public Guid Version { get; set; }
    public string Content { get; set; } = "";
}
