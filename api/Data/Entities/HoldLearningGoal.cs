namespace Mercantec.Tech.Api.Data.Entities;

public sealed class HoldLearningGoal
{
    public Guid HoldId { get; set; }
    public int SourceVersion { get; set; }
    public string EffectiveDate { get; set; } = "";
    public string SubjectCode { get; set; } = "";
    public string SubjectName { get; set; } = "";
    public int Number { get; set; }
    public string Text { get; set; } = "";
}
