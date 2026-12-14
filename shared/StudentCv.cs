namespace Mercantec.Tech.Contracts;

public sealed record CvItem(string Id, string Title, string Detail, string? Evidence = null,
    DateOnly? Date = null, string? Image = null, Guid? ProofToken = null, Guid? GitHubWorkspaceId = null, Guid? GroupProjectId = null);

public sealed record CvContributionSuggestion(string? Text);

// A copy the student chose to include. New test results never change a saved CV.
public sealed record CvSamspil(string Code, string Text, bool ShowType = false, bool ShowIllustration = false)
{
    public const int MaxLength = 1000;
}

public sealed record CvDraft(string Name, string Contact, string Summary, string Experience,
    string[] Excluded, Dictionary<string, string> Contributions, DateOnly? EducationStart = null, DateOnly? EducationEnd = null,
    string? AdditionalSubjects = null, CvSamspil? Samspil = null);

public sealed record StudentCv(Guid Subject, Guid Version, CvDraft Draft, CvItem[] Work, CvItem[] Badges, CvEducation Education);
public sealed record SaveCv(Guid Subject, Guid Version, CvDraft Draft);
