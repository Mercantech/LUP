namespace Mercantec.Tech.Web.Characters;

public sealed record CharacterPosters(string Pdf, string Thumbnail, IReadOnlyList<CharacterIllustration> Items)
{
    public const string SectionId = "plakater";

    public static CharacterPosters? For(string slug)
    {
        var folder = $"/images/characters/{slug}/posters";
        CharacterPosters Pair(string first, string firstAlt, string second, string secondAlt) =>
            new($"{folder}/a3.pdf", $"{folder}/thumb.webp",
            [
                new(first, $"{folder}/1.png", firstAlt, 560, 792) { Preview = $"{folder}/1.webp" },
                new(second, $"{folder}/2.png", secondAlt, 560, 792) { Preview = $"{folder}/2.webp" }
            ]);

        return slug switch
        {
            "lupp" => Pair(
                "Er hoppet for langt?", "LUPP springer mellem to klipper. Lær at teste din spilbane.",
                "Tegn det for mig!", "LUPP tegner et diagram i notesbogen."),
            "vatson" => Pair(
                "Hvem starter båndet?", "Følg signalet fra transportbåndets sensor med Vatson.",
                "En robot i margen?", "Vatson løfter et hjørne af siden. Brug robottens emojis i dine noter."),
            "gummianden" => Pair(
                "Hvor er fejlen?", "Gummianden undersøger en klamme med en lup. Forklar din kode højt.",
                "Hvad gik galt i går?", "Gummianden skriver fejl og løsninger i logbogen på sit papirskib."),
            "raymond" => Pair(
                "Hvem bestilte kaffe?", "Raymond kobler caféens kunder og ordrer med SQL JOIN.",
                "Hvor står det?", "Raymond leder på boghylderne. Find SQL på tværs af fag og forløb."),
            "bilbo" => Pair(
                "Jeg bestilte ét!", "Bilbo har fået to glas syltetøj. Byg et API til syltetøjsboden.",
                "Pakket til H2?", "Bilbo har pakket rygsækken. Se, hvad du skal lære på H2."),
            "chameleon" => Pair(
                "Banjo eller violin?", "Kamæleonen lytter til to instrumenter. Test din lydmodel på nye optagelser.",
                "Spil på tallene!", "Regnetegn springer fra Kamæleonens banjo. Prøv dagens Taljagt."),
            "knud" => Pair(
                "99 °C i min iglo?!", "Knuds måler viser først 21, så 99 og til sidst 22 °C. Prøv Knuds Linux-quiz.",
                "Hvad har vi for?", "Knud jagter en løbende computer. Find dine opgaver og læs din feedback."),
            "uptimedaddy" => Pair(
                "Hvem vækkede kongen?", "En alarm vækker UptimeDaddy. Find fejlen i serverens log.",
                "Hvem byggede det?", "UptimeDaddy viser en kaffebot frem. Se, hvad andre elever har bygget."),
            "whale" => Pair(
                "Anden først!", "Docker lader en lille båd prøve ruten. Rul din app ud lidt ad gangen.",
                "Hvad ændrede du?", "Docker skriver i kahytten. Se historikken i projektets notesbog."),
            "bee" => Pair(
                "Hvem tog honningen?", "Cyberbien undersøger en klistret musemarkør. Læs loggen, når alarmen går.",
                "Hvem må se med?", "Cyberbien holder en låst notesbog. Vælg, hvem du deler dine noter med."),
            "bat" => Pair(
                "Hvor langt til væggen?", "Næsebladet måler afstand med en ultralydssensor.",
                "Din tur på scenen", "Næsebladet står på en åben bog. Vælg Præsenter i din notesbog."),
            "gitmejsen" => Pair(
                "Kan de flettes?", "Gitmejsen binder to grene sammen. Flet to grene i Git.",
                "Hvad nåede du i dag?", "Gitmejsen tegner årringe. Brug dine commits til at skrive CV."),
            "karla" => Pair(
                "Er der plads?", "Pandekagerne vælter ud af Karlas telefon. Byg en opskriftsapp med Flutter.",
                "Ruller kameraet?", "Karla står klar med klaptræet. Føj en demovideo til dit projekt."),
            "iben" => Pair(
                "Skru op!", "Iben skubber lysdæmperen op. Tænd en lanterne med Blazor.",
                "En lys idé?", "Iben lyser en papirby op. Find idéer i projektkataloget."),
            "beaver" => Pair(
                "Holder det?", "Vandet sprøjter gennem Bævers dæmning. Test, hvem der må åbne en fil.",
                "Hvad lavede du i dag?", "Bæver skriver på en papirrulle. Fortæl om dagen i din logbog."),
            "fox" => Pair(
                "Hvem må låne?", "Ræv kigger gennem et kamera. Test reglerne for udlån af kameraer.",
                "Kun den side!", "Ræv flyver på en foldet papirside. Del én side fra din notesbog."),
            _ => null
        };
    }
}
