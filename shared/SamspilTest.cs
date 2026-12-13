namespace Mercantec.Tech.Contracts;

public sealed record SamspilQuestion(string Text, string Dimension, int Direction);
public sealed record SamspilSubmission(Guid Id, string Instrument, int[] Answers);
public sealed record SamspilAttempt(Guid Subject, SamspilResult? Result, int[] Answers, int[] Scores);

// Versioned snapshot of Mercantech/Personlighedstest web/src/data.js (questions)
// and web/src/engine.js (INSTRUMENT and score). Keep order and polarity together.
public static class SamspilTest
{
    public const string Instrument = "samarbejde-7e9ecc2b";
    public const int Minimum = 30;
    private static readonly string[] Dimensions = ["EI", "NS", "TF", "JP", "AT"];

    public static bool ValidAnswers(int[]? answers) =>
        answers is { Length: >= Minimum } && answers.Length <= Questions.Count && answers.All(a => a is >= -3 and <= 3);

    public static int[] Score(int[] answers)
    {
        if (!ValidAnswers(answers)) throw new ArgumentException("Ugyldige testsvar.", nameof(answers));
        var scores = new int[Dimensions.Length];
        for (var axis = 0; axis < Dimensions.Length; axis++)
        {
            int sum = 0, count = 0;
            for (var i = 0; i < answers.Length; i++)
            {
                if (Questions[i].Dimension != Dimensions[axis]) continue;
                sum += Questions[i].Direction * answers[i];
                count++;
            }
            // Math.round in JS rounds positive midpoint values upwards.
            scores[axis] = (int)Math.Round(50 + sum / (count * 3d) * 50, MidpointRounding.AwayFromZero);
        }
        return scores;
    }

    public static string Code(int[] scores)
    {
        if (scores.Length != Dimensions.Length || scores.Any(s => s is < 0 or > 100))
            throw new ArgumentException("Ugyldige scorer.", nameof(scores));
        return new string(Enumerable.Range(0, 4)
            .Select(i => scores[i] == 50 ? 'X' : Dimensions[i][scores[i] > 50 ? 0 : 1]).ToArray());
    }

    public static IReadOnlyList<SamspilQuestion> Questions { get; } = Array.AsReadOnly<SamspilQuestion>(
    [
        new("Jeg får energi af at løse en opgave sammen med andre.", "EI", 1),
        new("Jeg bliver optaget af de muligheder, en ny idé kan åbne.", "NS", 1),
        new("Når vi vælger en løsning, vægter jeg logiske argumenter højest.", "TF", 1),
        new("Jeg har det bedst, når vi aftaler en plan, før vi begynder.", "JP", 1),
        new("Jeg bevarer som regel roen, når noget uventet går galt.", "AT", 1),
        new("Jeg tænker bedst, når jeg først får lidt tid alene.", "EI", -1),
        new("Konkrete eksempler hjælper mig mere end abstrakte forklaringer.", "NS", -1),
        new("Jeg tænker først på, hvordan en beslutning påvirker de andre.", "TF", -1),
        new("Jeg vil helst holde flere muligheder åbne så længe som muligt.", "JP", -1),
        new("Jeg bruger ofte tid på at spekulere over, om mit arbejde er godt nok.", "AT", -1),
        new("Jeg tager gerne ordet, når gruppen skal i gang.", "EI", 1),
        new("Jeg leder efter mønstre på tværs af forskellige problemer.", "NS", 1),
        new("Jeg siger gerne imod en idé, hvis argumenterne ikke holder.", "TF", 1),
        new("Jeg deler gerne store opgaver op i tydelige delopgaver.", "JP", 1),
        new("Jeg kan slippe en fejl, når jeg har lært af den.", "AT", 1),
        new("Efter en dag med mange samtaler har jeg brug for ro.", "EI", -1),
        new("Jeg starter helst med det, vi allerede ved virker.", "NS", -1),
        new("Jeg gør meget ud af, at kritik bliver oplevet som hjælpsom.", "TF", -1),
        new("Jeg trives med at tilpasse dagens arbejde undervejs.", "JP", -1),
        new("Kritik bliver ofte ved med at fylde i mine tanker.", "AT", -1),
        new("Jeg finder ofte mine idéer ved at tale dem igennem.", "EI", 1),
        new("Jeg kan lide at forestille mig, hvordan et produkt kan udvikle sig.", "NS", 1),
        new("Jeg foretrækker tydelige kriterier frem for en fælles mavefornemmelse.", "TF", 1),
        new("Jeg kan lide at afslutte én opgave, før jeg starter på en ny.", "JP", 1),
        new("Jeg stoler som regel på min vurdering i en usikker situation.", "AT", 1),
        new("Jeg foretrækker at skrive mine tanker ned før et møde.", "EI", -1),
        new("Jeg lægger hurtigt mærke til detaljer, der ikke stemmer.", "NS", -1),
        new("Jeg forsøger at forstå personens perspektiv, før jeg vurderer en konflikt.", "TF", -1),
        new("En uventet ændring kan give mig ny motivation.", "JP", -1),
        new("Jeg sammenligner ofte min indsats med de andres.", "AT", -1),
        new("Jeg opsøger gerne nye samarbejdspartnere på holdet.", "EI", 1),
        new("Jeg vil gerne forstå de overordnede principper før detaljerne.", "NS", 1),
        new("En ubehagelig konklusion kan være nødvendig, hvis fakta peger på den.", "TF", 1),
        new("Jeg vil gerne have aftalt ansvar og deadlines tidligt.", "JP", 1),
        new("Jeg kan tage imod feedback uden at miste modet.", "AT", 1),
        new("Jeg foretrækker længere perioder med selvstændig fordybelse.", "EI", -1),
        new("Jeg lærer bedst ved at følge et praktisk eksempel.", "NS", -1),
        new("Det betyder meget for mig, at alle føler sig hørt i en beslutning.", "TF", -1),
        new("Jeg får ofte mine bedste idéer, mens jeg prøver mig frem.", "JP", -1),
        new("En uklar opgave kan gøre mig urolig.", "AT", -1),
        new("En livlig diskussion hjælper mig med at forstå et problem.", "EI", 1),
        new("Jeg udforsker gerne en uprøvet tilgang, selv om den er usikker.", "NS", 1),
        new("Jeg kan godt adskille en faglig uenighed fra mit forhold til personen.", "TF", 1),
        new("En overskuelig opgaveliste giver mig ro.", "JP", 1),
        new("Jeg er normalt tryg ved at vise arbejde, der ikke er perfekt endnu.", "AT", 1),
        new("Jeg vil helst forberede mit bidrag, før jeg deler det.", "EI", -1),
        new("Jeg foretrækker krav, der beskriver helt konkret, hvad der skal ske.", "NS", -1),
        new("Jeg vurderer en løsning ud fra de værdier, den understøtter.", "TF", -1),
        new("Jeg foretrækker fleksible rammer frem for en detaljeret tidsplan.", "JP", -1),
        new("Jeg genovervejer ofte en beslutning, efter den er truffet.", "AT", -1),
        new("Jeg synes, det er naturligt at præsentere gruppens arbejde.", "EI", 1),
        new("Jeg tænker ofte over alternative måder at løse samme opgave på.", "NS", 1),
        new("Jeg efterspørger dokumentation, når vi er uenige om en løsning.", "TF", 1),
        new("Jeg gør en indsats for at få ting færdige i god tid.", "JP", 1),
        new("Jeg kan acceptere, at ikke alle løsninger bliver lige gode.", "AT", 1),
        new("Jeg trives bedst med få samtaler i løbet af en arbejdsdag.", "EI", -1),
        new("Jeg stoler mest på erfaringer, jeg selv kan efterprøve.", "NS", -1),
        new("Jeg prioriterer ofte gruppens relationer, når to løsninger er lige gode.", "TF", -1),
        new("Jeg ændrer gerne retning, når jeg opdager en mere interessant mulighed.", "JP", -1),
        new("Jeg har svært ved at lægge projektet fra mig, når der er problemer.", "AT", -1),
        new("Jeg synes, det er nemmere at tænke, når der er andre at sparre med.", "EI", 1),
        new("Jeg synes, det er spændende, når en opgave kan tolkes på flere måder.", "NS", 1),
        new("Jeg synes, den bedste beslutning er den, der kan begrundes trin for trin.", "TF", 1),
        new("Jeg synes, det er rart at vide, hvad der sker i næste uge.", "JP", 1),
        new("Jeg synes, de fleste fejl er noget, man kan rette uden drama.", "AT", 1),
        new("Jeg vælger gerne at arbejde et sted, hvor jeg ikke bliver afbrudt.", "EI", -1),
        new("Jeg vil gerne have klare eksempler, før jeg begynder at bygge.", "NS", -1),
        new("Jeg synes, det er vigtigt, at beslutningen føles fair for dem, den rammer.", "TF", -1),
        new("Jeg arbejder bedst, når jeg kan skifte spor uden for meget planlægning.", "JP", -1),
        new("Jeg bliver hurtigt usikker, hvis andre virker mere sikre end mig.", "AT", -1),
        new("Jeg synes, en hurtig snak kan løse mere end en lang skriftlig tråd.", "EI", 1),
        new("Jeg ser ofte sammenhænge, andre først opdager senere.", "NS", 1),
        new("Jeg kan godt skære ind til sagen, når diskussionen bliver personlig.", "TF", 1),
        new("Jeg bliver mere tryg, når milepæle er skrevet ned.", "JP", 1),
        new("Jeg kan holde fokuset, selv når tidsplanen skrider.", "AT", 1),
        new("Jeg bliver hurtigt træt, når der er mange møder efter hinanden.", "EI", -1),
        new("Jeg holder mig tæt på det, der allerede er afprøvet i praksis.", "NS", -1),
        new("Jeg holder igen med kritik, hvis jeg kan mærke, at stemningen er skrøbelig.", "TF", -1),
        new("Jeg synes, for meget struktur kan gøre arbejdet tungt.", "JP", -1),
        new("Jeg tænker ofte på, hvad der kan gå galt, før jeg går i gang.", "AT", -1),
        new("Jeg synes, det er naturligt at invitere flere ind i en opgave.", "EI", 1),
        new("Jeg kan lide at skitsere en fremtidig version, før vi vælger den første.", "NS", 1),
        new("Jeg vil gerne måle en løsning på, hvad den faktisk opnår.", "TF", 1),
        new("Jeg vil gerne lukke beslutninger, så vi kan komme videre.", "JP", 1),
        new("Jeg synes, feedback er nyttig, også når den er direkte.", "AT", 1),
        new("Jeg foretrækker at sende en færdig tanke frem for at tænke højt.", "EI", -1),
        new("Jeg mister overblikket, hvis kravene er for abstrakte.", "NS", -1),
        new("Jeg spørger ofte, hvem der bliver hjulpet eller glemt i en beslutning.", "TF", -1),
        new("Jeg synes, det er fint at vente med at beslutte, til vi har prøvet mere.", "JP", -1),
        new("Jeg har brug for ekstra tid til at lande efter en skarp kommentar.", "AT", -1),
        new("Jeg synes, fælles brainstorm giver mig mere energi end alene-arbejde.", "EI", 1),
        new("Jeg synes, det er spændende at gætte, hvordan brugernes behov kan ændre sig.", "NS", 1),
        new("Jeg synes, en god beslutning skal kunne forklares uden at blande følelser ind.", "TF", 1),
        new("Jeg synes, en fast arbejdsrytme gør det lettere at levere stabilt.", "JP", 1),
        new("Jeg synes, jeg kan komme videre efter et nederlag uden at hænge fast i det.", "AT", 1),
        new("Jeg synes, det er lettere at koncentrere mig, når jeg ikke skal forklare undervejs.", "EI", -1),
        new("Jeg synes, det er vigtigere at få det nuværende behov helt på plads først.", "NS", -1),
        new("Jeg synes, en god beslutning også skal tage hensyn til, hvordan folk har det.", "TF", -1),
        new("Jeg synes, en fri arbejdsrytme gør det lettere at levere kreativt.", "JP", -1),
        new("Jeg synes, et nederlag kan fylde længe, også når jeg prøver at slippe det.", "AT", -1),
        new("Jeg synes, en åben dør og løbende snak passer godt til min arbejdsrytme.", "EI", 1),
        new("Jeg synes, metaforer og modeller hjælper mig med at forstå et system.", "NS", 1),
        new("Jeg synes, det er fair at pege på svagheder, også når det skaber uro.", "TF", 1),
        new("Jeg synes, det er rart at krydse ting af, så snart de er færdige.", "JP", 1),
        new("Jeg synes, jeg tør vise usikkerhed uden at miste autoritet.", "AT", 1),
        new("Jeg synes, det er rart at have et klart skift mellem fælles tid og egen tid.", "EI", -1),
        new("Jeg synes, trin-for-trin-vejledninger hjælper mig mere end store modeller.", "NS", -1),
        new("Jeg synes, det er fair at vente med skarp kritik, til personen er klar.", "TF", -1),
        new("Jeg synes, det er okay at lade flere tråde stå åbne, mens jeg finder den bedste vej.", "JP", -1),
        new("Jeg synes, jeg holder usikkerhed for mig selv, så andre ikke mister tillid.", "AT", -1),
        new("Jeg synes, jeg husker bedre, når jeg har talt en idé igennem med andre.", "EI", 1),
        new("Jeg synes, det er naturligt at spørge ‘hvad nu hvis’, midt i en opgave.", "NS", 1),
        new("Jeg synes, objektive mål er det bedste kompas, når vi er uenige.", "TF", 1),
        new("Jeg synes, klare aftaler om ‘færdig’ sparer os for forvirring senere.", "JP", 1),
        new("Jeg synes, de fleste udfordringer er midlertidige, hvis vi handler.", "AT", 1),
        new("Jeg synes, jeg bliver mere skarp, når jeg først har tænkt færdigt for mig selv.", "EI", -1),
        new("Jeg synes, det er bedst at holde sig til den aftalte løsning, til den er færdig.", "NS", -1),
        new("Jeg synes, fælles værdier er det bedste kompas, når vi er uenige.", "TF", -1),
        new("Jeg synes, ‘færdig’ gerne må være fleksibelt, til vi har lært mere.", "JP", -1),
        new("Jeg synes, udfordringer kan føles større, end de egentlig er.", "AT", -1),
        new("Jeg synes, det er naturligt at spørge kolleger, så snart jeg står fast.", "EI", 1),
        new("Jeg synes, nye vinkler på et gammelt problem er det, der driver mig.", "NS", 1),
        new("Jeg synes, jeg kan støtte en løsning, jeg ikke personligt synes om, hvis data taler for den.", "TF", 1),
        new("Jeg synes, jeg arbejder bedst, når ugen er planlagt i forvejen.", "JP", 1),
        new("Jeg synes, jeg kan sove godt, også når en opgave ikke er helt færdig.", "AT", 1),
        new("Jeg synes, jeg hellere vil løse det meste selv, før jeg beder om hjælp.", "EI", -1),
        new("Jeg synes, pålidelig teknik og kendte mønstre giver det bedste resultat.", "NS", -1),
        new("Jeg synes, jeg har svært ved at støtte en løsning, der føles forkert for gruppen.", "TF", -1),
        new("Jeg synes, jeg arbejder bedst, når jeg kan vælge dagens fokus efter energi.", "JP", -1),
        new("Jeg synes, uafsluttede opgaver ofte følger med mig hjem i tankerne.", "AT", -1),
        new("Jeg synes, et travlt fællesrum kan være motiverende, når vi bygger noget sammen.", "EI", 1),
        new("Jeg synes, det er okay at starte med en vision, også når detaljerne mangler.", "NS", 1),
        new("Jeg synes, det er vigtigt at skille problemet fra personerne i rummet.", "TF", 1),
        new("Jeg synes, det er vigtigt at lukke en fase, før vi åbner den næste.", "JP", 1),
        new("Jeg synes, jeg genfinder roen hurtigt efter en hektisk periode.", "AT", 1),
        new("Jeg synes, for meget larm og afbrydelser gør det svært at levere godt arbejde.", "EI", -1),
        new("Jeg synes, jeg bliver utryg, hvis vi ikke har konkrete trin at følge.", "NS", -1),
        new("Jeg synes, det er vigtigt at passe på relationerne, mens vi løser problemet.", "TF", -1),
        new("Jeg synes, det er vigtigt at kunne vende tilbage og ændre en fase, hvis noget nyt dukker op.", "JP", -1),
        new("Jeg synes, det tager tid for mig at lande, når presset har været højt.", "AT", -1),
        new("Jeg synes, jeg får hurtigere klarhed, når flere stemmer er med i starten.", "EI", 1),
        new("Jeg synes, det er spændende, når en løsning kan vokse i flere retninger.", "NS", 1),
        new("Jeg synes, den stærkeste argumentation er den, der holder uanset hvem der siger den.", "TF", 1),
        new("Jeg synes, det er rart at vide præcis, hvad der skal være færdigt i dag.", "JP", 1),
        new("Jeg synes, jeg kan stole på, at tingene nok skal gå, også midt i kaos.", "AT", 1),
        new("Jeg synes, jeg får hurtigere klarhed, når jeg først får ro til at sortere tanker.", "EI", -1),
        new("Jeg synes, det er spændende, når en løsning er skarp og afgrænset fra start.", "NS", -1),
        new("Jeg synes, den stærkeste argumentation også tager højde for, hvem der bliver ramt.", "TF", -1),
        new("Jeg synes, det er rart at kunne skifte fokus, hvis noget mere vigtigt dukker op.", "JP", -1),
        new("Jeg synes, kaos hurtigt får mig til at tvivle på, om jeg kan nå det.", "AT", -1),
    ]);
}
