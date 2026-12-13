using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Web.Components;

public sealed record SamspilCopy(string Name, string Family, int[] Portraits, string[] Strengths, string Tagline, string Suggestion)
{
    public string FamilyName => Family switch
    {
        "analysts" => "Analytikere",
        "diplomats" => "Diplomater",
        "sentinels" => "Vogtere",
        "explorers" => "Udforskere",
        _ => "Flere familier"
    };

    // Samspil's data.js and profile-content.js in gallery / sprite order.
    // The final sentence pair is an editable CV suggestion written for LUP.
    private static readonly Dictionary<string, SamspilCopy> Profiles = new()
    {
        ["INTJ"] = new("Arkitekt", "analysts", [0], ["Systemtænkning", "Selvstændig fordybelse", "Langsigtet overblik"],
            "Du ser det, der kan hænge bedre sammen.",
            "Jeg går gerne i dybden med en opgave og tegner, hvordan delene hænger sammen. Det hjælper mig med at forklare mine valg for holdet."),
        ["INTP"] = new("Logiker", "analysts", [1], ["Dyb analyse", "Nysgerrighed", "Præcise forklaringer"],
            "Du vil forstå, hvad der ligger bag.",
            "Jeg kan godt lide at finde årsagen til et problem. Jeg afprøver forskellige forklaringer og viser gerne en kollega, hvad jeg har fundet."),
        ["ENTJ"] = new("Kommandør", "analysts", [2], ["Prioritering", "Beslutningskraft", "Koordinering"],
            "Du får øje på retningen — og næste skridt.",
            "Jeg tager gerne initiativ til at afklare målet for en opgave. Sammen med holdet prioriterer jeg, hvad vi skal løse først."),
        ["ENTP"] = new("Debattør", "analysts", [3], ["Idérigdom", "Kritiske spørgsmål", "Fleksibilitet"],
            "Du finder muligheder i det, andre tager for givet.",
            "Jeg tænker bedst sammen med andre. Jeg stiller spørgsmål til vores første idé og foreslår andre måder at løse opgaven på."),
        ["INFJ"] = new("Fortaler", "diplomats", [4], ["Helhedsblik", "Lyttende samarbejde", "Formålsbevidsthed"],
            "Du leder efter meningen bag det, I skaber.",
            "Jeg lytter til forskellige synspunkter og prøver at finde det fælles mål. Jeg spørger gerne, hvem vores løsning skal hjælpe."),
        ["INFP"] = new("Mægler", "diplomats", [5], ["Indlevelse", "Kreativitet", "Sans for værdier"],
            "Du vil skabe noget, du kan stå inde for.",
            "Jeg sætter mig gerne i brugerens sted. Når vi er uenige, undersøger jeg, hvad der er vigtigt for hver af os, før vi vælger en løsning."),
        ["ENFJ"] = new("Protagonist", "diplomats", [6], ["Facilitering", "Motivation", "Opmærksomhed på andre"],
            "Du ser, hvad mennesker kan få til at lykkes sammen.",
            "Jeg trives med at samle folk om en opgave. Jeg inviterer flere ind i samtalen og hjælper med at få aftalerne på plads."),
        ["ENFP"] = new("Aktivist", "diplomats", [7], ["Engagement", "Nye forbindelser", "Åbenhed"],
            "Du får nye muligheder til at føles levende.",
            "Jeg får ofte idéer ved at tale med andre. Jeg kan godt lide at bygge videre på en kollegas forslag og afprøve det sammen."),
        ["ISTJ"] = new("Logistiker", "sentinels", [8], ["Pålidelighed", "Detaljesans", "Systematik"],
            "Du gør det grundigt. Så andre kan regne med det.",
            "Jeg foretrækker at arbejde systematisk. Jeg deler opgaven op i trin og tjekker resultatet op mod det, vi har aftalt."),
        ["ISFJ"] = new("Beskytter", "sentinels", [9], ["Omsorg", "Vedholdenhed", "Praktisk opfølgning"],
            "Du får øje på det, der får hverdagen til at fungere.",
            "Jeg lægger mærke til, hvor en kollega har brug for en hånd. Jeg følger gerne op på de små aftaler, der får fælles opgaver i mål."),
        ["ESTJ"] = new("Leder", "sentinels", [10], ["Planlægning", "Tydelighed", "Gennemførelse"],
            "Du skaber overblik, der bliver til handling.",
            "Jeg trives med at skabe overblik over fælles opgaver. Jeg aftaler gerne med holdet, hvem der gør hvad, og hvornår vi følger op."),
        ["ESFJ"] = new("Konsul", "sentinels", [11], ["Samarbejde", "Opfølgning", "Tydelig kommunikation"],
            "Du binder mennesker og aftaler sammen.",
            "Jeg holder gerne kontakten mellem dem, der løser hver sin del af en opgave. Jeg følger op og spørger, om vi har brug for at ændre planen."),
        ["ISTP"] = new("Virtuos", "explorers", [12], ["Fejlfinding", "Praktiske eksperimenter", "Ro i handling"],
            "Du finder ud af det ved at få hænderne i det.",
            "Jeg lærer bedst ved at prøve tingene af. Når noget fejler, ændrer jeg én ting ad gangen og viser holdet, hvad der virker."),
        ["ISFP"] = new("Eventyrer", "explorers", [13], ["Sans for oplevelse", "Tilpasning", "Praktisk kreativitet"],
            "Du mærker forskellen i de små detaljer.",
            "Jeg arbejder gerne med konkrete eksempler. Jeg viser tidlige udkast til andre og bruger deres feedback til at justere løsningen."),
        ["ESTP"] = new("Entreprenør", "explorers", [14], ["Handlekraft", "Tilpasning", "Hurtig afprøvning"],
            "Du skaber bevægelse ved at prøve dig frem.",
            "Jeg går gerne i gang med et lille forsøg, så vi hurtigt kan se, om en idé virker. Jeg tilpasser løsningen undervejs sammen med holdet."),
        ["ESFP"] = new("Entertainer", "explorers", [15], ["Nærvær", "Formidling", "Praktisk samarbejde"],
            "Du gør arbejdet levende og får andre med.",
            "Jeg trives med at løse praktiske opgaver sammen med andre. Jeg viser gerne vores arbejde frem og spørger ind til, hvad vi kan gøre bedre."),
    };

    public static IEnumerable<string> Codes => Profiles.Keys;

    public static SamspilCopy For(string code)
    {
        if (Profiles.TryGetValue(code, out var profile)) return profile;
        if (!SamspilResult.IsValidCode(code)) throw new ArgumentException("Ukendt Samspil-profil.", nameof(code));

        // Keep the axis order from Samspil's expandTypeCodes. All matches determine
        // the family, even when neighborTypeCodes only shows four portraits.
        static string Choices(char letter, string axis) => letter == 'X' ? axis : letter.ToString();
        var matches = (from energy in Choices(code[0], "EI")
                       from information in Choices(code[1], "NS")
                       from decision in Choices(code[2], "TF")
                       from approach in Choices(code[3], "JP")
                       select Profiles[$"{energy}{information}{decision}{approach}"]).ToArray();

        var family = matches.All(m => m.Family == matches[0].Family) ? matches[0].Family : "balanced";
        var step = Math.Max(1, matches.Length / 4);
        var portraits = matches.Chunk(step).Select(group => group[step / 2].Portraits[0]).ToArray();
        return new("Midterprofil", family, portraits, [],
            "Et X betyder, at dine svar ligger midt mellem to præferencer.", BalancedSuggestion(code));
    }

    // Keep an X neutral instead of assigning the student to a neighbouring type.
    private static string BalancedSuggestion(string code)
    {
        var start = code[0] switch
        {
            'E' => "Jeg taler gerne idéer igennem med holdet fra starten.",
            'I' => "Jeg tænker gerne en opgave igennem, før jeg deler mine forslag.",
            _ => "Jeg veksler mellem at arbejde selvstændigt og at sparre med andre."
        };
        var next = code[1] switch
        {
            'N' => "Jeg undersøger gerne flere muligheder, før vi vælger en retning.",
            'S' => "Jeg tager gerne udgangspunkt i konkrete eksempler fra lignende opgaver.",
            _ when code[2] == 'T' => "Jeg sammenligner fordele og ulemper, før vi beslutter os.",
            _ when code[2] == 'F' => "Jeg spørger ind til, hvordan vores valg påvirker andre.",
            _ when code[3] == 'J' => "Jeg trives med at aftale de næste trin på forhånd.",
            _ when code[3] == 'P' => "Jeg vil gerne have plads til at prøve nye løsninger undervejs.",
            _ => "Jeg tilpasser min arbejdsform til opgaven og dem, jeg arbejder sammen med."
        };
        return $"{start} {next}";
    }
}
