namespace Mercantec.Tech.Contracts;

public sealed record CtfWorkshopIndex(CtfWorkshopRow[] Mine, CtfWorkshopRow[] Queue);
public sealed record CtfWorkshopRow(Guid ChallengeId, Guid VersionId, int Number, long Revision,
    string Title, string Category, string State, DateTime UpdatedAtUtc, bool Mine, bool Reviewing);
public sealed record CtfWorkshopHistory(int Number, string State, DateTime DateUtc, string Feedback, string? Reviewer);
public sealed record CtfWorkshopAction(long Revision, string? Input = null);
public sealed record CtfWorkshopDetail(CtfWorkshopRow Row, CtfWorkshopDraft Draft, CtfMaterial[] Materials,
    string Description, string Code, string[] Answers, int[] Verified, CtfWorkshopHistory[] History, bool CanTest);

public sealed class CtfWorkshopDraft
{
    public long Revision { get; set; }
    public string Title { get; set; } = "";
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public string Hint { get; set; } = "";
    public string Code { get; set; } = "";
    public string Link { get; set; } = "";
    public int StartPoints { get; set; } = 100;
    public int MinPoints { get; set; } = 50;
    public int Drop { get; set; }
    public bool Dynamic { get; set; }
    public string Template { get; set; } = "sum";
    public int FlagCount { get; set; } = 1;
    public List<string> Flags { get; set; } = [""];
    public List<Guid> AssetIds { get; set; } = [];
    public Guid? LabVersionId { get; set; }
    public bool LabWeb { get; set; } = true;
    public bool LabTerminal { get; set; }
}

public sealed record CtfWorkshopUpload(Guid Id, string Name);
