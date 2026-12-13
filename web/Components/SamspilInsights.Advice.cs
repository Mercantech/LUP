namespace Mercantec.Tech.Web.Components;

public partial class SamspilInsights
{
    private sealed record Advice(string Learning, string Stuck, string Phrase);

    // Learning exercises, support and conversation prompts from Samspil web/src/profile-content.js.
    private static Advice AdviceFor(string code) => code switch
    {
        "INTJ" => new(
            "Tegn, hvordan et nyt begreb hænger sammen med noget, du allerede kender. Hvilket problem løser det? Afprøv din forklaring i et minimalt program. Lad resultatet vise, om din model faktisk holder.",
            "Hvis du bliver ved med at designe, så vælg én antagelse, der kan testes på 20 minutter. Mere overblik kommer også fra at bygge.",
            "Jeg har en foreløbig model. Vil I hjælpe mig med at finde det, jeg har overset?"),
        "INTP" => new(
            "Skriv, hvad du ikke forstår, som et spørgsmål, der kan besvares med et eksempel eller en afprøvning. Lav et lille eksempel, hvor din forklaring måske ikke virker. Undersøg forskellen mellem forventning og resultat.",
            "Hvis du åbner flere og flere spor, så læg de ekstra spørgsmål på en liste. Afslut først det spørgsmål, der blokerer gruppens næste skridt.",
            "Jeg undersøger én usikkerhed. Om 20 minutter deler jeg det, der har betydning for vores valg."),
        "ENTJ" => new(
            "Beskriv, hvad du selv skal kunne forklare eller udføre, når du er færdig med opgaven. Brug det nye stof til en afgrænset udfordring, hvor du kan se, om din forståelse holder.",
            "Hvis du bliver utålmodig, så undersøg, om gruppen mangler viden, tryghed eller en beslutning. De tre problemer kræver forskellige næste skridt.",
            "Her er mit forslag til retning. Hvad ser I, som kan gøre det bedre eller få os til at vælge anderledes?"),
        "ENTP" => new(
            "Brug det samme lille problem til at undersøge to tilgange. Hvad gør de hver især lettere? Afprøv en uenighed i kode eller et eksempel, så I får andet end argumenter at vælge ud fra.",
            "Når en ny idé virker mere spændende end den næsten færdige opgave, så skriv den ned. Afslut én lille leverance, før du åbner et nyt spor.",
            "Jeg vil gerne udfordre én antagelse. Bagefter vælger vi en løsning og giver den en reel chance."),
        "INFJ" => new(
            "Find en situation, hvor en anden får glæde af, at du forstår det nye stof. Tegn sammenhængen mellem begreberne, og giv dig selv lidt ro til at formulere, hvad du endnu ikke forstår.",
            "Hvis du venter på, at opgaven føles helt rigtig, så vælg ét lille behov, du kan arbejde med nu. Meningen kan blive tydeligere undervejs.",
            "Jeg er bekymret for, hvem denne løsning overser. Kan vi undersøge det sammen, før vi beslutter os?"),
        "INFP" => new(
            "Brug et emne eller en bruger, du er nysgerrig på, når du øver et nyt teknisk begreb. Vælg én funktion, som udtrykker det vigtigste i din idé, og byg den før resten.",
            "Hvis alle muligheder føles vigtige, så aftal, hvem I vil hjælpe først. Vælg et foreløbigt fokus, og gem de andre hensyn synligt til senere.",
            "Det vigtige for mig er, at brugeren føler sig forstået. Hvad er den mindste løsning, der kan hjælpe med det?"),
        "ENFJ" => new(
            "Skriv, hvad du selv vil lære, før du hjælper med at fordele gruppens opgaver. Brug en makker til at skiftes til at forklare stoffet. Begge skal få tid til selv at prøve.",
            "Hvis din dag går med at hjælpe alle andre, så book en konkret opgave til din egen fordybelse. Aftal, hvem der håndterer gruppens spørgsmål imens.",
            "Jeg vil gerne støtte dig. Har du brug for et spørgsmål, et forslag eller lidt plads til at finde din egen løsning?"),
        "ENFP" => new(
            "Brug et nyt begreb til en lille funktion, du selv har lyst til at se i verden. Fortæl, hvad du tror, og bed makkeren stille spørgsmål. Skriv den vigtigste opdagelse ned bagefter.",
            "Hvis du starter mere, end du afslutter, så vælg dagens ene vigtigste levering. Gem de andre idéer et sted, hvor du ved, at de ikke bliver glemt.",
            "Jeg har flere idéer, men lad os vælge én, vi kan gøre færdig og vise i dag."),
        "ISTJ" => new(
            "Følg et lille eksempel og forklar, hvad hvert trin gør, før du ændrer noget. Skift et input eller et krav, og undersøg, hvordan resultatet ændrer sig. Skriv din opdagelse ned.",
            "Hvis du mangler en præcis opskrift, så skriv, hvad du ved, og hvad der er uklart. Aftal én antagelse, du kan arbejde ud fra og kontrollere bagefter.",
            "Jeg vil gerne forstå risikoen. Kan vi teste den nye metode på én lille opgave, før vi vælger?"),
        "ISFJ" => new(
            "Få demonstreret et lille forløb, og skriv de vigtigste trin med dine egne ord. Prøv opgaven selv, mens en makker stiller spørgsmål i stedet for at overtage tastaturet.",
            "Hvis du siger ja til endnu en hjælpeopgave, så kig først på din egen læring. Aftal, hvad der skal flyttes eller deles, før du tager mere ind.",
            "Jeg kan hjælpe med det her, hvis vi fordeler noget andet. Jeg vil også gerne have tid til at lære denne del selv."),
        "ESTJ" => new(
            "Beskriv, hvad du skal kunne gøre med det nye stof, og find en øvelse, der viser det. Afprøv løsningen og kontrollér, om den opfylder kravene. Undersøg også, hvorfor den virker.",
            "Hvis en plan bliver ved med at skride, så undersøg usikkerheden bag opgaverne. En kort fælles afklaring kan hjælpe mere end en strammere deadline.",
            "Hvad har vi lært siden planen blev lavet, og hvilken del skal vi justere for at komme godt videre?"),
        "ESFJ" => new(
            "Brug et eksempel fra gruppens projekt, så du kan se, hvor den nye viden skal bruges. Skift mellem at vise løsningen og stille spørgsmål. Tjek, at du selv kan gentage opgaven bagefter.",
            "Hvis du venter på, at alle bliver enige, så aftal, hvordan I vil vælge. To små afprøvninger kan gøre beslutningen lettere end endnu en runde meninger.",
            "Vi kan godt være uenige og stadig arbejde godt sammen. Hvilken indvending skal vi undersøge, før vi vælger?"),
        "ISTP" => new(
            "Kør et lille program eller følg et konkret eksempel, før du læser alle detaljer. Gæt på resultatet, ændr ét input eller én linje, og undersøg forskellen. Brug den til at forstå princippet.",
            "Hvis du prøver mange ændringer uden overblik, så stop og skriv din hypotese. Skift én ting ad gangen, så du ved, hvad der faktisk gjorde forskellen.",
            "Jeg tror, fejlen opstår her. Vil du følge mit forsøg og sige, hvis min forklaring ikke hænger sammen?"),
        "ISFP" => new(
            "Undersøg en konkret løsning, og læg mærke til, hvad brugeren gør, og hvad der sker bagefter. Ændr en lille del og prøv den af. Sammenlign oplevelsen med den oprindelige version.",
            "Hvis du ved, at noget føles forkert, men ikke kan forklare det, så vis to varianter. Bed en makker udføre samme opgave i begge og se, hvad der sker.",
            "Jeg vil gerne vise to versioner. Lad os se, hvilken der gør opgaven tydeligst for brugeren."),
        "ESTP" => new(
            "Brug det nye stof til at få én lille ting til at fungere, så du hurtigt kan se resultatet. Skift input, fjern noget eller gør opgaven lidt sværere. Undersøg, hvor din første løsning holder op med at virke.",
            "Hvis du bliver ved med at lappe på samme problem, så stop og undersøg årsagen. Et lille reproducerbart eksempel kan spare dig for mange hurtige gæt.",
            "Jeg kan lave et lille forsøg nu. Bagefter tjekker vi sammen, hvad der virker, og hvad der stadig mangler."),
        "ESFP" => new(
            "Start med en demonstration, og forbind det nye stof med en konkret handling og dens resultat. Øv først med en makker, og gentag derefter opgaven alene, så du mærker, hvad du selv kan.",
            "Hvis en stor opgave føles usynlig, så vælg et delresultat til de næste 25 minutter. Aftal et kort tidspunkt, hvor du kan vise din fremgang bagefter.",
            "Lad os se nogen prøve funktionen. Jeg vil især vide, hvor de bliver i tvivl, så vi kan forbedre næste version."),
        _ => new(
            "Vælg en dimension med X. Prøv begge arbejdsformer på to små, lignende opgaver. Læg mærke til, hvad der hjælper dig i gang, og hvad der hjælper dig i mål.",
            "Tag udgangspunkt i den opgave, du sidder med lige nu. Hvilken af de to tilgange har du endnu ikke prøvet? Bed en makker om at vise et konkret eksempel.",
            "Jeg kan genkende begge måder at arbejde på. Skal vi prøve dem af og tale om, hvornår hver af dem hjælper os?")
    };
}
