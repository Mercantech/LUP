namespace Mercantec.Tech.Api.Data.Entities;

public sealed class StandardQuest
{
    public Guid Id { get; set; }
    public string TemplateSlug { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string SubmissionMode { get; set; } = "individual";
    public string Kind { get; set; } = "main";
    public bool Required { get; set; } = true;
    public int Version { get; set; } = 1;
}
