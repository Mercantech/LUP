namespace Mercantec.Tech.Web.Theming;

/// <summary>The freely available platform themes, shared by both appearance menus.</summary>
public static class ThemeCatalog
{
    public static IReadOnlyList<ThemeDefinition> All { get; } = Array.AsReadOnly<ThemeDefinition>(
    [
        new("system", "System", "screen", "Følger enhedens lyse eller mørke udseende."),
        new("light", "Lyst", "star", "Platformens lyse grundtema."),
        new("dark", "Mørkt", "star", "Platformens mørke grundtema."),
        new("christmas", "Jul", "snow", "Julelys, gaver og interaktiv sne."),
        new("newyear", "Nytår", "firework", "Midnatsblå og guld, fyrværkeri, programmeringsfejl og kombinerbare boosts."),
        new("hacker", "Hacker", "terminal", "Grønne terminalfarver og en hændelsesøvelse i Cyberlab."),
        new("arcade", "LUP Arcade", "game", "Pixels og retrospil med LUP-logoet. Spil Snake, Logo Stack og Pixel Breaker."),
        new("birthday", "Fødselsdag", "cake", "Festfarver og Kagekaos: stabl kagelag på en helt hvid spilflade."),
        new("valentine", "Valentine", "heart", "Rosafarver og en lille date med LUPs karakterer. Vælg, hvad du vil sige."),
        new("easter", "Påske", "egg", "Find æg rundt på siderne. Sjældne æg giver flere point på månedens rangliste.")
    ]);

    public static ThemeDefinition Find(string? id) =>
        All.FirstOrDefault(theme => theme.Id == id) ?? All[0];

    public static string? FromFragment(string? fragment) => fragment switch
    {
        "#lup-arcade" => "arcade",
        "#lup-birthday" => "birthday",
        "#lup-valentine" => "valentine",
        "#lup-easter" => "easter",
        _ => null
    };
}

public sealed record ThemeDefinition(string Id, string Name, string Icon, string Description);
