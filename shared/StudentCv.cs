namespace Mercantec.Tech.Contracts;

public sealed record CvItem(string Id, string Title, string Detail, string? Evidence = null,
    DateOnly? Date = null, string? Image = null, Guid? ProofToken = null, Guid? GitHubWorkspaceId = null);

public sealed record CvContributionSuggestion(string? Text);

public sealed record CvDraft(string Name, string Contact, string Summary, string Experience,
    string[] Excluded, Dictionary<string, string> Contributions, DateOnly? EducationStart = null, DateOnly? EducationEnd = null, string? AdditionalSubjects = null);

public sealed record StudentCv(Guid Subject, Guid Version, CvDraft Draft, CvItem[] Work, CvItem[] Badges, CvEducation Education);
public sealed record SaveCv(Guid Subject, Guid Version, CvDraft Draft);
