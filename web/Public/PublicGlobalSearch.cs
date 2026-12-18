using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Games;
using Category = Mercantec.Tech.Contracts.GlobalSearchCategories;

namespace Mercantec.Tech.Web.Public;

public static class PublicGlobalSearch
{
    public static IEnumerable<GlobalSearchHit> Search(string? query, string category = Category.All)
    {
        var term = string.Join(' ', SearchWords(query));
        if (term.Length == 0) return [];

        return PublicCatalog.Search(term).Select(hit => new GlobalSearchHit(CategoryFor(hit.Kind), hit.Kind, hit.Title,
                hit.Href, "Oversigt", hit.Description))
            .Concat(GameHits().Concat(PublicPages()).Where(hit => Matches(hit, term)))
            .Where(hit => category == Category.All || hit.Category == category);
    }

    public static IEnumerable<GlobalSearchHit> MemberPages()
    {
        yield return new(Category.Pages, "Side", "Min profil", "/profile", "Konto og indstillinger", "Skift profilnavn og tema.");
        yield return new(Category.Pages, "Side", "Dagens citat", "/dagens-citat", "OLC-infoskærmen",
            "Foreslå et citat eller en motiverende besked. Underviserne vælger dagens tekst.");
        yield return new(Category.Pages, "Side", "Samspil", "/samspil", "Personlighedstest", "Tag testen, mød de 16 personlighedstyper og brug resultatet i dit CV.");
        yield return new(Category.Pages, "Side", "Samspil i softwareprojekter", "/samspil/software", "Software", "Se, hvordan 16 personlighedstyper kan bidrage, når I udvikler en app.");
        yield return new(Category.Pages, "Side", "Mit univers", "/profile#mit-univers", "Min profil");
        yield return new(Category.Pages, "Side", "Mine hold", "/courses", "Undervisning");
        yield return new(Category.Pages, "Side", "Mine projekter", "/projects/mine", "Mit univers");
        yield return new(Category.Pages, "Side", "Min avatarsamling", "/profile/character", "Mit univers");
        yield return new(Category.Pages, "Side", "Min lejlighed", "/apartment", "Mit univers", "Indret din lejlighed med møbler.");
        yield return new(Category.Pages, "Side", "Butik", "/universe/shop", "Mit univers", "Find møbler og avatartøj.");
    }

    private static IEnumerable<GlobalSearchHit> PublicPages()
    {
        yield return new(Category.Pages, "Side", "Oversigt", "/library", "LUP");
        yield return new(Category.Pages, "Side", "Flashkort", "/flashkort", "Videnstjek",
            "Øv H2 med 30 karakterkort om Web API, EF Core, Docker og PostgreSQL. Hent kortene som PDF.");
        yield return new(Category.Pages, "Side", "Anonym evaluering", "/eval", "Undervisning",
            "Indtast koden fra din underviser, og giv feedback uden login.");
        yield return new(Category.Pages, "Side", "Projekter", "/projects", "LUP", "Udforsk offentlige projekter og kildekode på GitHub.");
        yield return new(Category.Pages, "Side", "Hjælp", "/help", "LUP", "Søg i spørgsmål og svar om hold, opgaver, afleveringer, notesbøger, kalender og Lectio. Start rundvisningen i LUP.");
        yield return new(Category.Pages, "Vejledning", "MCP-guide til Codex og Claude", "/mcp-guide", "Hjælp",
            "Forbind Codex eller Claude til LUP, og redigér kladder i holdets og teoriens notesbøger.");
        yield return new(Category.Pages, "Pensum", "MCP – Model Context Protocol", "https://mcp.mercantec.tech/", "Undervisning",
            "Følg et værktøjskald, træf valg i interaktive fortællinger, og udforsk kataloget over MCP-servere.");
        yield return new(Category.Pages, "Side", "Praktisk information", "/info", "Mercantec",
            "FAQ, Q&A, spørgsmål og svar, Datahouse, parkering, lokaler, studiekort, GitHub, Canva for Education, EDU, Lectio, Learnspace, Teams, karakterer, fremmøde og fravær.");
        yield return new(Category.Pages, "Side", "Om LUP", "/sources", "LUP", "Lokal UndervisningsPlatform.");
        yield return new(Category.Pages, "Side", "Privatliv", "/privacy", "LUP");
    }

    public static string[] SearchWords(string? query) => (query ?? "").Split((char[]?)null,
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static bool Matches(GlobalSearchHit hit, string query) => SearchWords(query).All(word =>
        (hit.Title + " " + hit.Kind + " " + hit.Context + " " + hit.Description).Contains(word, StringComparison.CurrentCultureIgnoreCase));

    public static IOrderedEnumerable<GlobalSearchHit> Rank(IEnumerable<GlobalSearchHit> hits, string query)
    {
        var term = string.Join(' ', SearchWords(query));
        return hits.OrderBy(hit => hit.Title.Equals(term, StringComparison.CurrentCultureIgnoreCase) ? 0
                : hit.Title.StartsWith(term, StringComparison.CurrentCultureIgnoreCase) ? 1
                : hit.Title.Contains(term, StringComparison.CurrentCultureIgnoreCase) ? 2 : 3)
            .ThenBy(hit => hit.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(hit => hit.Href, StringComparer.Ordinal);
    }

    private static string CategoryFor(string kind) => kind switch
    {
        "Forløb" or "Fag" or "Emne" => Category.Courses,
        "Badgekrav" => Category.Badges,
        "Karakter" => Category.Characters,
        _ => Category.Projects
    };

    private static IEnumerable<GlobalSearchHit> GameHits()
    {
        yield return new(Category.Games, "Spiloversigt", "Spil", GamesCatalog.Path, "LUP", "Arena, daglige spil og klassiske spil.");
        yield return new(Category.Games, "Spil", "Sociale spil og Werewolf", "/games/social", "LUP", "Opret en lobby til Werewolf eller deltag med en kode.");
        yield return new(Category.Games, "Spil", "LUP Arena", "/games/arena", "LUP", "Træn mod computeren eller spil online med venner.");
        yield return new(Category.Games, "Vejledning", "Arduino Oplà-guide", GamesCatalog.GuidePath, "Spil");
        foreach (var game in DailyGameProgressCatalog.Games)
            yield return new(Category.Games, "Dagligt spil", game.Title, $"{GamesCatalog.Path}/{game.Id}", "LUP", game.ScoreDescription);
        foreach (var game in GamesCatalog.Classics)
            yield return new(Category.Games, "Klassisk spil", game.Name, game.Path, "Spil", game.Description);
    }
}
