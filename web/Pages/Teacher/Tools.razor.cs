using Mercantec.Tech.Web.Navigation;
using Mercantec.Tech.Web.Polls;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Pages.Teacher;

public partial class Tools
{
    private sealed record Category(string Id, string Title, string Icon, Tool[] Tools);
    private sealed record Tool(string Href, string Title, string Icon, string Tone, string Description, string Keywords = "");
    private sealed record HoldTool(string View, string Title, string Icon, string Keywords = "")
    {
        public string Href(Guid id) => View switch
        {
            "roulette" => WorkspaceNavigation.Roulette(id),
            "graph" => WorkspaceNavigation.HoldGraph(id),
            "home-game" => $"/teacher/home-game/{id}",
            _ => WorkspaceNavigation.Hold(id, View)
        };
    }

    private static readonly Category[] Categories =
    [
        new("undervisning", "Undervisning", "Presentation", [
            new("/teacher/planner", "Min kalender", "CalendarDays", "blue", "Se din Outlook-kalender og planlæg undervisningen.", "skema aftaler"),
            new("/notes", "Notesbøger", "NotebookPen", "purple", "Skriv og udgiv sider i forløbseditoren.", "notesbog undervisningsmateriale"),
            new("/videnstjek?vis=administrer", "Videnstjek", "ListChecks", "teal", "Lav øvelser og se elevernes svar.", "quiz test flashkort"),
            new("/teacher/polls", "Afstemninger", "ChartColumnIncreasing", "orange", $"Stil spørgsmål eller start et {PollDesign.MoodLabel}.", "poll humør"),
            new("/teacher/eval", "Evalueringer", "ClipboardList", "purple", "Del en kode og se holdets anonyme svar.", "eval feedback spørgeskema"),
            new("/teacher/home-game", "Hjem.exe", "HousePlug", "teal", "Afprøv din bolig og del starterkode med holdet.", "spil smart home iot"),
            new("/valgfag?vis=administrer", "Administrér valgfag", "ListTodo", "blue", "Opret valgfagshold og se tilmeldinger."),
            new("/courses/template", "Undervisningsplaner", "BookOpenCheck", "teal", "Find læringsmål og ugeplaner.", "fagplaner"),
            new("/library", "Bibliotek", "LibraryBig", "orange", "Find fag, materialer og projekter.", "undervisningsmaterialer")
        ]),
        new("opfoelgning", "Elever og opfølgning", "GraduationCap", [
            new("/teacher/students", "Elever", "GraduationCap", "blue", "Se arbejdsplads og senest beståede skoleforløb.", "elevoversigt læreplads"),
            new("/notifications", "Til opfølgning", "Inbox", "orange", "Find afleveringer til vurdering og læs beskeder.", "feedback notifikationer"),
            new("/teacher/badges", "Badgeanmodninger", "BadgeCheck", "purple", "Godkend eller afvis anmodninger om badges."),
            new("/teacher/notebooks", "Elevnotesbøger", "NotebookText", "teal", "Læs og kommentér elevernes noter og logbøger.", "notesbog logbog"),
            new("/teacher/notebook-templates", "Logbogsskabeloner", "BookCopy", "purple", "Opret og udgiv fælles skabeloner til logbøger."),
            new("/lectio", "Lectio", "ContactRound", "blue", "Tilknyt elevkonti og åbn elevvisningen.", "elever hold kobling vuf")
        ]),
        new("opsaetning", "Opsætning", "Settings2", [
            new("/OLC/Styring", "OLC-infoskærm", "MonitorCog", "blue", "Vælg indhold og send beskeder til skærmene.", "dashboard styring"),
            new("/users", "Brugere", "UserRoundCog", "purple", "Se roller og konti. Kræver administratoradgang i Mercantec Auth."),
            new("/emojis", "Emojis", "Smile", "orange", "Administrér fælles emojis til sider og feedback."),
            new("/extension", "LUP til Chrome", "Puzzle", "teal", "Forbind din browserudvidelse til LUP.", "extension plugin"),
            new("/teacher/updates", "Nyt i LUP", "Newspaper", "blue", "Se nye funktioner og ændringer.", "nyheder opdateringer"),
            new("/teacher/tools/indlaesning", "Indlæsningsskærmen", "Clapperboard", "purple", "Afspil opstarten og se figurernes replikker.", "karakterer loading")
        ])
    ];

    private static readonly HoldTool[] HoldTools =
    [
        new("content", "Forløb", "BookOpen", "undervisning"),
        new("quests", "Quests", "Target", "opgaver"),
        new("submissions", "Afleveringer", "FileCheck2", "vurdering feedback opgaver"),
        new("calendar", "Holdkalender", "CalendarClock", "skema"),
        new("groups", "Grupper", "UsersRound"),
        new("roulette", "Grupperoulette", "Shuffle", "tilfældige grupper"),
        new("materials", "Materialer", "FolderOpen"),
        new("polls", "Afstemninger", "ChartColumnIncreasing", PollDesign.MoodLabel),
        new("graph", "Sidegraf", "Network"),
        new("home-game", "Hjem.exe", "HousePlug", "spil smart home iot"),
        new("settings", "Holdindstillinger", "Settings2", "opsætning")
    ];

    private const string HoldCategory = "holdvaerktoejer";
    private static readonly (string Id, string Title, string Icon)[] Filters =
    [
        ("", "Alle værktøjer", "LayoutGrid"),
        (HoldCategory, "Holdværktøjer", "UsersRound"),
        .. Categories.Select(category => (category.Id, category.Title, category.Icon))
    ];

    private string _category = "";
    private string _search = "";
    private ElementReference _searchField;

    private static string Normalize(string value) => value.ToLowerInvariant()
        .Replace("æ", "ae").Replace("ø", "oe").Replace("å", "aa").Replace("é", "e");

    private bool Includes(string id) => _category.Length == 0 || _category == id;

    private static bool Matches(string[] terms, string text)
    {
        if (terms.Length == 0) return true;
        var normalized = Normalize(text);
        return terms.All(term => normalized.Contains(term, StringComparison.Ordinal));
    }

    private Category[] FindCategories(string[] terms) =>
        Categories.Where(category => Includes(category.Id))
            .Select(category => category with
            {
                Tools = category.Tools.Where(tool =>
                    Matches(terms, $"{category.Title} {tool.Title} {tool.Description} {tool.Keywords}")).ToArray()
            })
            .Where(category => category.Tools.Length > 0).ToArray();

    private static string ResultSummary(Category[] sections, bool showHolds, bool showGuide)
    {
        var count = sections.Sum(section => section.Tools.Length);
        var results = new List<string>();
        if (showHolds) results.Add("Holdværktøjer");
        if (count > 0) results.Add(count == 1 ? "1 værktøj" : $"{count} værktøjer");
        if (showGuide) results.Add("Rundvisning i LUP");
        return results.Count == 0 ? "Ingen værktøjer fundet" : string.Join(", ", results);
    }

    private async Task SelectCategory(string id)
    {
        _category = id;
        // The desktop menu stays visible when the first row of results is above the viewport.
        await Js.InvokeVoidAsync("window.scrollTo", 0, 0);
    }

    private async Task ClearSearch()
    {
        _search = "";
        await _searchField.FocusAsync();
    }
}
