using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Web.Components;

public static class ProjectQuestLinks
{
    public static string Open(Guid projectId, string requirement) => $"/projects/group/{projectId}" + (requirement switch
    {
        "readme" => "/git",
        "logbook" => "/notes",
        "description" => "?edit=true",
        "image" => "/video?image=true",
        "video" => "/video",
        _ => ""
    });

    internal static ProjectQuestSummary[] Published(ProjectCard project) =>
        project.Quests.Where(q => q.Published && q.ProjectRequirement != null)
            .OrderBy(q => q.ProjectRequirement switch { "description" => 0, "readme" => 1, "image" => 2, _ => 3 })
            .ToArray();

    internal static string Progress(ProjectQuestSummary quest) =>
        quest.Completed ? "Løst" : quest.TemplateReadme ? "Skriv jeres egen tekst" :
        quest.ProjectMinWords is int min ? $"{quest.WordCount ?? 0} af {min} ord" :
        quest.ProjectRequirement == "image" ? "Mangler billede" : "Mangler video";
}
