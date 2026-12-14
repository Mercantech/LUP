namespace Mercantec.Tech.Contracts;

public sealed class ProjectHoldGuide
{
    public Guid RequestId { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public bool Lectio { get; set; }
    public string LectioKey { get; set; } = "";
    public string ClassName { get; set; } = "";
    public DateOnly? StartsOn { get; set; }
    public DateOnly? EndsOn { get; set; }
    public List<Guid> Teachers { get; set; } = [];
    public string? TemplateSlug { get; set; }
    public string CourseTitle { get; set; } = "";
    public string Goals { get; set; } = "";
    public bool PublishCourse { get; set; }
    public List<GuideQuest> Standards { get; set; } = [];
    public List<GuidePupil> Pupils { get; set; } = [];
    public string GroupMode { get; set; } = "later";
    public string GroupSet { get; set; } = "Projektgrupper";
    public string TitlePattern { get; set; } = "{gruppe}";
    public bool LinkCourse { get; set; } = true;
    public Guid? BindingId { get; set; }
    public bool AllowEmpty { get; set; } = true;
    public string Templates { get; set; } = "";
    public bool Video { get; set; }
    public string VideoTitle { get; set; } = "Vis jeres projekt";
    public string VideoDescription { get; set; } = "Upload en demovideo i gruppens projekt.";
    public bool PublishVideo { get; set; }
    public bool LimitToSet { get; set; }
    public DateTimeOffset? DeadlineUtc { get; set; }
    public int Xp { get; set; } = QuestRewards.XpOnApproval;
    public int Gold { get; set; } = QuestRewards.GoldOnApproval;
    public int DraftVersion { get; set; }
    public int Step { get; set; } = 1;

    public string[] TemplateNames() => Templates.Split(['\r','\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    public IEnumerable<IGrouping<string, GuidePupil>> Groups() => Pupils.Where(p => !string.IsNullOrWhiteSpace(p.Group))
        .GroupBy(p => p.Group.Trim(), StringComparer.OrdinalIgnoreCase);
}
public sealed class GuidePupil
{
    public string Name { get; set; } = "";
    public string? LectioId { get; set; }
    public Guid? UserSub { get; set; }
    public string Group { get; set; } = "";
}
public sealed class GuideQuest
{
    public Guid Id { get; set; }
    public int Version { get; set; }
    public bool Selected { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public bool Published { get; set; }
    public bool Video { get; set; }
}
public sealed record GuideChoice(Guid Id, string Name);
public sealed record GuideOptions(GuideChoice[] Teachers, GuideChoice[] Organizations, ProjectHoldGuide? Draft);
public sealed record GuidePlan(string[] Subjects, string[] Goals, StandardQuestView[] Quests);
