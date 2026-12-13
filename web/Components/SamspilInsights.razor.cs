using Microsoft.AspNetCore.Components;

namespace Mercantec.Tech.Web.Components;

public partial class SamspilInsights
{
    [Parameter, EditorRequired] public string Code { get; set; } = "";
    [Parameter, EditorRequired] public int[] Scores { get; set; } = [];

    private sealed record Reading(string Meaning, string Practice);
    private sealed record Axis(string Id, string Title, string LeftLabel, string RightLabel, string Question,
        string Context, Reading Left, Reading Right, Reading Middle);

    // Samspil web/src/feedback.js. A near-midpoint result still has a letter unless it is exactly 50.
    private string Tendency(int score, int index)
    {
        var text = Math.Abs(score - 50) switch
        {
            0 => "Præcis i midten",
            < 10 => "Tæt på midten",
            < 25 => "Moderat tendens",
            _ => "Tydelig tendens"
        };
        return index == 4 ? text : $"{text} ({Code[index]})";
    }

    private static readonly Axis[] Axes =
    [
        new("EI", "Energi", "Ekstrovert", "Introvert", "Hvornår tænker du bedst?",
            "Nogle finder ordene i samtalen. Andre har glæde af at tænke en idé igennem i fred først. Begge måder at arbejde på kan give plads til gode bidrag.",
            new("Du tænker måske bedst højt sammen med andre.",
                "Giv alle to minutter til at skrive, før I taler sammen. Fortæl, hvilken idé du stadig overvejer, og hør, hvad de andre fandt frem til."),
            new("Du finder måske ro til at tænke, når du arbejder alene.",
                "Bed om dagsordenen før næste møde. Skriv ét forslag og ét spørgsmål, som du kan dele tidligt, mens gruppen stadig overvejer mulighederne."),
            new("Du kan have glæde af både samtale og ro til fordybelse.",
                "Løs én opgave alene og en lignende med en makker. Hvornår forstod du mest, og hvornår havde du mest energi bagefter?")),
        new("NS", "Information", "Intuitiv", "Observerende", "Hvad lægger du først mærke til?",
            "En ny opgave kan starte med en idé om, hvordan tingene hænger sammen, eller med noget, du kan se og afprøve. I et projekt har I brug for begge perspektiver.",
            new("Du får måske først øje på mønstre og nye muligheder.",
                "Vælg en antagelse i jeres idé. Skriv, hvad du forventer, at brugeren vil gøre. Lad en makker prøve en lille prototype og sammenlign."),
            new("Du søger måske først et eksempel, der virker i praksis.",
                "Tag en løsning, du kender godt, og find én anden måde at løse samme opgave på. Afprøv begge med de samme data."),
            new("Måske vil du både forstå idéen og se den virke.",
                "Forklar princippet bag en funktion. Vis derefter, hvad der skal komme ud, når du giver den ét bestemt input. Hvad blev mere tydeligt?")),
        new("TF", "Beslutninger", "Analytisk", "Værdiorienteret", "Hvad vejer tungest, når du vælger?",
            "Du kan lægge vægt på klare kriterier eller begynde med, hvem valget påvirker. Teknik og menneskelige hensyn kan pege i hver sin retning.",
            new("Du sammenligner måske løsninger ud fra tydelige krav.",
                "Når du læser en makkers kode, så beskriv det, du ser, og hvad det kan betyde. Slut med et spørgsmål, der inviterer til at finde en løsning sammen."),
            new("Du overvejer måske først, hvem løsningen hjælper.",
                "Vælg én bekymring for en bruger. Beskriv, hvad der bliver svært, og aftal, hvordan I kan se, om en ændring gør opgaven lettere."),
            new("Du afvejer måske tekniske krav og hensynet til brugerne.",
                "Skriv tekniske konsekvenser i én kolonne og konsekvenser for brugerne i en anden. Hvilket hensyn er vigtigst i netop denne beslutning?")),
        new("JP", "Arbejdsform", "Struktureret", "Udforskende", "Hvor meget vil du aftale på forhånd?",
            "En plan kan give arbejdsro. Frihed til at justere undervejs kan give plads til nye opdagelser. Jeres behov kan skifte fra idé til aflevering.",
            new("Du får måske ro af at kende næste skridt på forhånd.",
                "Sæt et klart mål for næste opgave. Aftal et tidspunkt, hvor I kan ændre planen, hvis et forsøg viser noget uventet."),
            new("Du prøver måske flere veje, før du vælger en løsning.",
                "Brug 30 minutter på at undersøge to muligheder. Giv derefter gruppen en anbefaling, og skriv de øvrige idéer ned til senere."),
            new("Et klart mål og en åben vej dertil kan passe dig godt.",
                "Skriv ned, hvad I allerede kan aftale, og hvad I skal undersøge. Vælg et tidspunkt, hvor I beslutter, hvordan I går videre.")),
        new("AT", "Reaktion på pres", "Rolig", "Selvgranskende", "Hvordan reagerer du på fejl og feedback?",
            "Nogle går hurtigt videre efter en fejl. Andre gennemgår den flere gange for at lære af den. Opgaven, din erfaring og den støtte, du får, kan ændre din reaktion. Denne skala står uden for typekoden.",
            new("Du kan måske hurtigt lægge en fejl bag dig.",
                "Skriv én ting, der virkede i jeres demo, og én ændring ud fra den feedback, I fik. Spørg, hvad de andre stadig er usikre på."),
            new("Du genovervejer måske dine valg efter feedback.",
                "Aftal med en makker, hvornår dit udkast er klar til at blive vist. Bed om svar på ét konkret spørgsmål, og vælg derefter én forbedring."),
            new("Din reaktion på fejl kan skifte med opgaven.",
                "Sammenlign en opgave, hvor du følte dig tryg, med én, hvor du var usikker. Hvad var forskelligt ved tiden, forventningerne eller hjælpen?"))
    ];

    private static readonly (string Key, string Name, string Description)[] Families =
    [
        ("analysts", "Analytikere", "Idéer og logik"),
        ("diplomats", "Diplomater", "Mennesker og mening"),
        ("sentinels", "Vogtere", "Overblik og grundighed"),
        ("explorers", "Udforskere", "Praktiske forsøg")
    ];

    // Match engine.js familyAffinity, including the JS operation order and first-largest rounding adjustment.
    internal static int[] FamilyShares(int[] scores)
    {
        var (n, t, j) = (scores[1], scores[2], scores[3]);
        int[] weights = [n * t, n * (100 - t), (100 - n) * j, (100 - n) * (100 - j)];
        var shares = weights.Select(weight => (int)Math.Round(weight / 10000d * 100, MidpointRounding.AwayFromZero)).ToArray();
        shares[Array.IndexOf(shares, shares.Max())] += 100 - shares.Sum();
        return shares;
    }
}
