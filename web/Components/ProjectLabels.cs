namespace Mercantec.Tech.Web.Components;

internal static class ProjectLabels
{
    internal static string Git(string status) => status switch
    {
        "ready" => "Repo klar", "access" => "Tjek adgang", "paused" => "Sat på pause", "choice" => "Vælg repo",
        "setup" => "Afventer underviser", "error" => "Prøv Git igen", "archived" => "Arkiveret",
        "provisioning" => "Opretter repo", _ => "Afventer Git"
    };
    internal static string Readme(string status) => status switch
    {
        "synced" => "Synkroniseret", "missing" => "Ikke oprettet", "removed" => "Fjernet i Git",
        "declined" => "Lukket uden godkendelse", "conflict" => "Løs konflikt", "blocked" => "Skrivning afvist", "approval" => "Afventer godkendelse", "error" => "Synkroniseringsfejl", "access" => "Mangler adgang",
        "pending" => "Henter", _ => "Afventer repo"
    };
}
