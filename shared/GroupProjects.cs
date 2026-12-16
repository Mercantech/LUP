namespace Mercantec.Tech.Contracts;

public sealed record GroupProjectBoard(ProjectCard[] Projects, bool CanManage, string[] Ungrouped,
    bool AutomationPaused, int SettingsVersion, int MissingProjects, ArchivedGroupProject[]? Archived = null);
public sealed record ArchivedGroupProject(Guid Id, string Title, string Group, int Version);
public sealed record ProjectCard(Guid Id, Guid HoldId, Guid WorkspaceId, string HoldName, string ClassName, string Plan,
    string GroupName, string SetName, string Title, string Description, string Teacher, DateOnly? StartsOn, DateOnly? EndsOn,
    int Version, bool CanManage, bool CanEdit, string[] Members, string[] Subjects, ProjectCourseOption[] Courses,
    Guid? CoverId, int VideoCount, int PageCount, string GitStatus, string ReadmeStatus, bool MissingAccess,
    ProjectQuestSummary[] Quests, bool Imported, bool GitPaused, bool Processing, string? CoverAlt = null,
    int GroupVersion = 0, string? GroupTitlePattern = null, bool AutomationPaused = false);
public sealed record ProjectCourseOption(Guid Id, string Title, string Goals, bool Selected, bool Published);
public sealed record ProjectQuestSummary(Guid Id, string Title, DateTimeOffset? DeadlineUtc, bool Video, bool Published,
    Guid? SubmissionId, int Revision, Guid[] ApprovedMembers, int FeedbackCount, string? ProjectRequirement = null,
    int? ProjectMinWords = null, int? WordCount = null, bool Completed = false, bool TemplateReadme = false);
public sealed record EditGroupProject(string Title, string Description, int Version, Guid[]? CourseIds = null,
    DateOnly? StartsOn = null, DateOnly? EndsOn = null, string? GroupName = null, int? GroupVersion = null)
{
    public static string SuggestedTitle(string? pattern, string groupName)
    {
        var title = (pattern ?? "{gruppe}").Replace("{gruppe}", groupName);
        return title.Length is > 0 and <= 180 ? title : groupName;
    }
}
public sealed record ProjectSwitch(bool Paused, int Version);
public sealed record ProjectImportPreview(ProjectImportRow[] Groups, string[] GameQuests, int Files, int PreviousRuns);
public sealed record ProjectImportRow(Guid Id, string Name, bool Archived, bool Created, int MemberCount,
    int Submissions, long? CurrentRepo, ExistingProjectRepo[] Repos, bool Paused);
public sealed record ExistingProjectRepo(Guid Id, string Name, long? RepoId);
public sealed record ProjectImportSelection(Dictionary<Guid, Guid> Repositories, Guid[] EnableGit);
