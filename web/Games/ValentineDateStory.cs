using Mercantec.Tech.Web.Characters;

namespace Mercantec.Tech.Web.Games;

public enum ValentineDateStyle { Playful, Curious, Quiet }
public sealed record ValentineDateChoice(string Id, string Label, string Detail);
public sealed record ValentineDateScene(string Title, string Place, string Narration, string Dialogue, IReadOnlyList<ValentineDateChoice> Choices);
public sealed record ValentineDateDecision(string Id, string Label, string Reaction, int Warmth);
public sealed record ValentineDateOutcome(string Title, string Dialogue, string Description);
public sealed record ValentineDateVoice(ValentineDateStyle Style, string Note, string Opening, string Signature);

/// <summary>Authored fiction. Names and artwork always come from the character catalog.</summary>
public static class ValentineDateStory
{
    public static ValentineDateSession Begin(CharacterProfile character) => new(character, VoiceFor(character));

    public static ValentineDateVoice VoiceFor(CharacterProfile character) => character.Slug switch
    {
        "lupp" => new(ValentineDateStyle.Playful, "Falder for leg, skæve idéer og en god blyant.",
            "Jeg har skitseret tre idéer til vores date. Ingen af dem kræver et game design-dokument. Endnu.",
            "Min blyant er ellers aldrig stille. Det er faktisk ret rart bare at være her med dig."),
        "raymond" => new(ValentineDateStyle.Quiet, "Holder af ro, gode spørgsmål og relationer med plads til begge.",
            "Jeg har øvet mig på en åbningsreplik om relationer. Men måske skal vi bare begynde med et hej?",
            "Jeg plejer at forklare relationer med tabeller. Den her er lidt sværere at tegne. På en god måde."),
        "bee" => new(ValentineDateStyle.Curious, "Elsker nysgerrighed og mennesker, der spørger først.",
            "Bare rolig. Jeg har ikke lavet et sikkerhedstjek af din invitation. Jeg syntes bare, den lød hyggelig.",
            "Jeg lægger mærke til små signaler. Som at du faktisk lytter, når jeg fortæller noget."),
        "gitmejsen" => new(ValentineDateStyle.Curious, "Samler på små historier og nye begyndelser.",
            "Jeg havde tænkt mig at skrive en perfekt første besked. Så blev det til fjorten kladder. Hej!",
            "Det er min yndlingsting ved en ny historie: Man ved ikke, hvilken retning den tager endnu."),
        "whale" => new(ValentineDateStyle.Quiet, "Nyder havneluft, varme drikke og tid til at være til stede.",
            "Jeg har lagt kaptajnskasketten fra mig. I aften behøver vi ikke nå en afgang.",
            "Jeg kender mange havne. Men godt selskab er stadig det bedste sted at lægge til."),
        "gummianden" => new(ValentineDateStyle.Quiet, "Er en varm lytter med sans for en lille pause.",
            "I dag må koden godt vente. Jeg vil hellere høre, hvordan din dag har været.",
            "Du behøver ikke finde på noget smart. Jeg kan faktisk rigtig godt lide, når du bare siger det, du mener."),
        "iben" => new(ValentineDateStyle.Playful, "Bliver glad af lys, små overraskelser og noget, I skaber sammen.",
            "Jeg har taget en lille lanterne med. Mest fordi den er pæn. Lidt fordi jeg var nervøs.",
            "Der er så meget, man kan bygge. Men nogle gange er det bedste bare at dele et lille øjeblik."),
        "karla" => new(ValentineDateStyle.Playful, "Kan lide opfindsomhed, strandfund og planer med plads til en omvej.",
            "Jeg fandt en muslingeskal på vejen. Den ligner et hjerte, hvis man holder den helt rigtigt.",
            "Jeg flytter tit rundt på ting for at få dem til at passe. Det er dejligt, når selskabet allerede føles rigtigt."),
        _ => new(ValentineDateStyle.Curious, "Er klar på et nysgerrigt møde og en historie, I finder på sammen.",
            $"Jeg plejer at tale meget om {Subject(character)}. Men i dag vil jeg også gerne lære dig at kende.",
            "Jeg havde ikke en færdig plan for i aften. Det er hyggeligt at finde på den sammen med dig.")
    };

    internal static string Subject(CharacterProfile character) => character.Tags.FirstOrDefault() ?? "nye idéer";
}

public sealed class ValentineDateSession
{
    private readonly List<ValentineDateDecision> _decisions = [];
    private readonly ValentineDateVoice _voice;
    internal ValentineDateSession(CharacterProfile character, ValentineDateVoice voice) { Character = character; _voice = voice; }
    public CharacterProfile Character { get; }
    public int SceneIndex { get; private set; }
    public bool Complete { get; private set; }
    public bool AwaitingContinue => !Complete && _decisions.Count > SceneIndex;
    public int Chemistry => _decisions.Sum(choice => choice.Warmth);
    public IReadOnlyList<ValentineDateDecision> Decisions => _decisions.AsReadOnly();
    public ValentineDateDecision? Reaction => AwaitingContinue ? _decisions[SceneIndex] : null;
    public string Plan => _decisions.FirstOrDefault()?.Id ?? "";
    public string PlanLabel => Plan switch { "play" => "en spilcafé", "explore" => "en lille opdagelsestur", "quiet" => "kaffe i et roligt hjørne", _ => "jeres første møde" };

    public ValentineDateScene Scene => SceneIndex switch
    {
        0 => new("Første invitation", "Et lille bord til to", "Der er sat to kopper frem. Resten af aftenen er ikke planlagt endnu.", _voice.Opening,
        [new("play", "Skal vi spille noget sammen?", "En spilcafé og et spil, ingen af os kender."),
         new("explore", "Skal vi finde et nyt yndlingssted?", "En lille tur med plads til at fare hyggeligt vild."),
         new("quiet", "Lad os finde et roligt hjørne.", "Noget varmt i koppen og god tid til at snakke.")]),
        1 => new("Lidt tættere på", PlanLabel, $"I har valgt {PlanLabel}. Efter den første lille latter bliver der stille et øjeblik.", _voice.Signature,
        [new("listen", "Hvad gør dig glad, når du har fri?", "Giv plads til en historie, du ikke allerede kender."),
         new("honest", "Jeg var faktisk lidt nervøs for at spørge.", "Fortæl noget ærligt om dig selv."),
         new("showoff", "Jeg har forberedt en hel præsentation om mig!", "Find din mest overdrevne salgstale frem.")]),
        _ => ThirdScene()
    };

    public bool Choose(string choiceId)
    {
        if (Complete || AwaitingContinue) return false;
        var choice = Scene.Choices.FirstOrDefault(item => item.Id == choiceId);
        if (choice is null) return false;
        var (reaction, warmth) = SceneIndex switch
        {
            0 => InvitationReaction(choiceId),
            1 => ConversationReaction(choiceId),
            _ => SurpriseReaction(choiceId)
        };
        _decisions.Add(new(choice.Id, choice.Label, reaction, warmth));
        return true;
    }

    public void Continue()
    {
        if (!AwaitingContinue) return;
        if (SceneIndex == 2) Complete = true;
        else SceneIndex++;
    }

    public ValentineDateOutcome Outcome => Chemistry switch
    {
        >= 5 => new("En date mere?", $"Det her føles som begyndelsen på noget. Må jeg invitere dig næste gang? — {Character.Name}",
            "I fandt både plads til hinandens idéer og til en lille overraskelse. Der er allerede en ny aftale i luften."),
        >= 3 => new("Der var noget i luften", $"Vi er måske ikke helt ens. Men jeg vil gerne høre resten af din historie. — {Character.Name}",
            "Lidt nerver, et par grin og en god samtale. Måske skal næste møde være et sted, I vælger sammen."),
        _ => new("En god ny ven", $"Tak for en hyggelig aften. Skal vi tage en vennekop kaffe en anden dag? — {Character.Name}",
            "Der kom ingen store gnister i dag, men I fik en lille historie sammen. En god ven er også en fin begyndelse.")
    };

    private ValentineDateScene ThirdScene() => Plan switch
    {
        "play" => new("Planen tager en drejning", "Spilcaféen", "Spilæsken mangler den sidste brik. I kigger på hinanden. Hvad nu?",
            "Vi har vist fundet den mest utraditionelle udgave af spillet. Har du en idé?",
            [new("invent", "Vi opfinder en ny regel sammen.", "Gør den manglende brik til en del af spillet."),
             new("ask", "Vi spørger værten og vælger et andet spil.", "Find en løsning, som I begge har lyst til."),
             new("pause", "Vi lægger spillet væk og snakker i stedet.", "Det vigtigste sidder allerede på den anden side af bordet.")]),
        "explore" => new("Planen tager en drejning", "Et kryds på turen", "Et lille skilt peger mod udsigten. Den planlagte sti går den anden vej.",
            "Vi kan følge planen. Eller tage den lille omvej. Hvad har du lyst til?",
            [new("invent", "Lad os finde på en lille udfordring på vejen.", "Saml tre ting, der kunne være begyndelsen på en historie."),
             new("ask", "Vi undersøger udsigten sammen.", "En lille omvej, som I begge siger ja til."),
             new("pause", "Skal vi finde en bænk og nyde roen?", "Gør plads til en pause i stedet for endnu en destination.")]),
        _ => new("Planen tager en drejning", "Caféens sidste kage", "Tjeneren kommer hen. Der er kun ét stykke af den kage, I begge havde kig på.",
            "Én kage. To meget interesserede gæster. Det er en lille udfordring.",
            [new("invent", "Vi deler den og giver den en fjollet anmeldelse.", "Halv kage, dobbelt så mange stjerner."),
             new("ask", "Hvad har du mest lyst til? Vi finder på noget.", "Spørg først, og vælg derefter sammen."),
             new("pause", "Vi deler kagen og tager os god tid.", "Der er ingen grund til at skynde sig.")])
    };

    private (string, int) InvitationReaction(string choice)
    {
        var preferred = _voice.Style switch { ValentineDateStyle.Playful => "play", ValentineDateStyle.Quiet => "quiet", _ => "explore" };
        var warmth = choice == preferred ? 2 : 1;
        var reaction = (Character.Slug, choice) switch
        {
            ("lupp", "play") => "Et spil, vi ikke kender? Perfekt. Jeg lover kun at foreslå to ekstra regler. Måske tre.",
            ("lupp", "explore") => "Så tegner vi vores eget banekort undervejs. Du vælger første sving!",
            ("lupp", _) => "En blyant, en kop og godt selskab. Den idé kan jeg faktisk godt lide.",
            ("raymond", "quiet") => "Et lille bord med plads til to. Jeg tror, det er den bedste relation, jeg har set i dag.",
            ("raymond", "play") => "Jeg kan ikke love, at jeg ikke sorterer spillekortene. Men jeg kan love at prøve noget nyt.",
            ("raymond", _) => "Så må kortet godt være lidt upræcist. Det vigtigste er vist, hvem jeg følges med.",
            ("bee", "explore") => "Ja! Vi spørger hinanden før de store sving. Den slags samarbejde kan jeg godt lide.",
            ("gitmejsen", "explore") => "En helt ny gren af aftenen. Jeg er med! Lad os finde det første lille spor.",
            ("whale", "quiet") => "Roligt farvand og en varm kop. Du taler lige til en kaptajns hjerte.",
            ("gummianden", "quiet") => "Det lyder rart. Her behøver ingen af os at have et hurtigt svar.",
            ("iben", "play") => "Så tager jeg lanternen med hen til spillebordet. Vi bygger en lille aften af det.",
            ("karla", "play") => "Jeg har en muslingeskal, vi kan bruge som spillebrik. Nu bliver det personligt!",
            _ when choice == preferred => $"Det er lige min slags aften. Jeg er glad for, at du foreslog det. — {Character.Name}",
            _ => $"Det havde jeg ikke selv fundet på. Men jeg vil gerne prøve det sammen med dig. — {Character.Name}"
        };
        return (reaction, warmth);
    }

    private (string, int) ConversationReaction(string choice) => choice switch
    {
        "listen" => (Character.Slug switch
        {
            "raymond" => "Jeg læser faktisk gamle rejsebøger. Måske kan vi vælge et sted fra én af dem en dag?",
            "lupp" => "Jeg tegner spil, der aldrig skal udgives. Bare for sjov. Vil du se den mærkeligste idé?",
            "bee" => "Jeg kan godt lide blomstersteder uden en plan. Det er sødt, at du spørger om andet end arbejde.",
            "gitmejsen" => "Jeg samler små historier fra folk, jeg møder. Nu får du din egen side i min lille bog.",
            "whale" => "Jeg går ned til vandet uden at skulle sejle nogen steder. Vil du med derned en anden dag?",
            "gummianden" => "Jeg lytter til regnen. Og nogle gange til jazz. Du må gerne vælge næste nummer.",
            _ => $"Det er et godt spørgsmål. Der er faktisk meget mere ved mig end {ValentineDateStory.Subject(Character)}. Skal jeg fortælle?"
        }, _voice.Style == ValentineDateStyle.Curious ? 2 : 1),
        "honest" => (_voice.Style == ValentineDateStyle.Quiet
            ? "Det var jeg også. Så er det jo meget rart, at ingen af os behøver spille en rolle her."
            : "Det er jeg glad for, at du siger. Vi kan godt være lidt nervøse og stadig have en god aften.", 2),
        _ => ("En hel præsentation? Så kræver jeg mindst én pinlig historie og en meget kort afslutning! Du får et varmt grin, og I lægger salgstalen væk.", 0)
    };

    private (string, int) SurpriseReaction(string choice)
    {
        var preferred = _voice.Style switch { ValentineDateStyle.Playful => "invent", ValentineDateStyle.Quiet => "pause", _ => "ask" };
        var reaction = choice switch
        {
            "invent" => _voice.Style == ValentineDateStyle.Playful
                ? "Den her lille omvej er blevet min yndlingsdel af aftenen. Jeg vil gerne finde på flere skøre ting sammen med dig."
                : "Du får mig til at smile. Jeg er måske ikke helt så spontan, men det er rart at prøve noget nyt.",
            "ask" => _voice.Style == ValentineDateStyle.Curious
                ? "Tak, fordi du spørger. Det føles rart at vælge næste skridt sammen med dig."
                : "Lad os vælge sammen. Vi behøver ikke få aftenen til at passe i en færdig plan.",
            _ => _voice.Style == ValentineDateStyle.Quiet
                ? "Ja. Lad os blive lidt her. Der er nogle pauser, man har lyst til at gøre længere."
                : "En pause kan vi godt tage. Så får jeg endelig tid til at høre resten af din historie."
        };
        if (_decisions.ElementAtOrDefault(1)?.Id == "honest") reaction += " Og du behøver altså ikke være nervøs længere.";
        return (reaction, choice == preferred ? 2 : 1);
    }
}
