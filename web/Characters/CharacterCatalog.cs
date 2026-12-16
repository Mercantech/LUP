using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Web.Characters;

/// <summary>Shared editorial profiles; independent of accounts and course data.</summary>
public static class CharacterCatalog
{
    public static IReadOnlyList<CharacterProfile> All { get; } =
    [
        new("lupp", "LUPP", "Underviser i Game Design", "Game Design · LUP", false,
            "Den lilla Game Design-underviser, der hjælper dig fra den første spilidé til gameplay, styring og feedback.",
            "LUPP underviser i Game Design. Med blyanten klar hjælper han dig med at undersøge, hvad spilleren gør, hvem spillet er til, og hvordan styring og feedback hænger sammen. Han giver plads til flere idéer, før du vælger den, du vil afprøve. Du møder ham også som AI-hjælper i Notion-editoren og som fyrværkerifigur i nytårstemaet.",
            ["Game Design", "Spilidéer", "Gameplay og feedback"],
            [new("Game Design", "/images/characters/lupp/lupp-game-design.png", "LUPP, en lilla lerfigur med store øjne og en blyant, klar til at undervise i Game Design"),
             new("Nytår", "/images/newyear/lup-fireworks-player.png", "LUPP med et fyrværkerirør i nytårstemaet")],
            [new("Fra idé til spil", "LUPP hjælper med gameplay loops, målgrupper, styring, regler og balancen mellem held og færdigheder. Idéen samles i et mini-GDD, så andre kan forstå og afprøve den."),
             new("Vis, lyt og ret til", "Vis din spilidé, lyt til én styrke, ét spørgsmål og ét forslag, og vælg derefter en forbedring. Det er en del af designarbejdet at undersøge og prøve igen."),
             new("En hjælpende hånd i editoren", "I Notion-editoren hjælper LUPP med ny tekst, omskrivning og Mermaid-diagrammer. Du vælger selv, hvad du vil arbejde videre med."),
             new("Klar til nytår", "I nytårstemaet skyder LUPP fyrværkeri mod programmeringsfejl. Spillet startes frivilligt og gendanner siden, når du afslutter.")],
            [new("Se Game Design-forløbet", "/courses/template/game-design", false, false),
             new("Åbn Game Design i Notion", "https://app.notion.com/p/Game-Design-3c6123f464aa8158906ae7c7a3643328", true, false),
             new("Åbn notesbøger", "/notes", false, true), new("Vælg nytårstema", "/profile#indstillinger", false, true)])
        {
            Portrait = new("Game Design", "/images/about/lupp.webp", "LUPP, en lilla lerfigur med store øjne og en blyant, klar til at undervise i Game Design"),
            Reactions = ReactionsFor("lupp"),
            LargeReactionPreviews = true,
            ReactionsDescription = "LUPPs reaktioner fra Game Design: fra den første spilidé og skitse til playtest, feedback og et nyt forsøg. Find et motiv, åbn originalen, eller hent den som transparent PNG.",
            Scenes = OutfitScenes("lupp",
                "LUPP i mørk smoking og lilla butterfly ved premieren på et spil.",
                "LUPP i turkis blomsterskjorte tegner en spilbane i sandet med sin gule blyant på en veranda ved havet."),
            IllustrationsDescription = "Illustrationer fra Game Design-forløbet og Rune Run, hvor den lilla figur afprøver spillets regler. Åbn et billede i fuld størrelse, eller hent originalen som PNG.",
            Illustrations =
            [
                new("Gameplay loop", "/images/characters/lupp/01-gameplay-loop.png", "LUPP viser et gameplay loop: se, handl, se resultatet og ret til.", 1536, 1024),
                new("Målgruppe og spillesituation", "/images/characters/lupp/02-maalgruppe-og-spillesituation.png", "LUPP undersøger, hvem der spiller, og om spillet bruges i køen, sammen eller med én hånd.", 1536, 1024),
                new("Fra input til handling", "/images/characters/lupp/03-fra-input-til-handling.png", "Illustration af vejen fra spillerens input gennem spillets regel til en handling og synlig feedback.", 1536, 1024),
                new("Sensorer og input", "/images/characters/lupp/04-sensorer-og-input.png", "LUPP præsenterer sensorer og mulige input til spil med Arduino Oplà som controller.", 1536, 1024),
                new("Output og feedback", "/images/characters/lupp/05-output-og-feedback.png", "Illustration af lys, lyd og skærm som feedback, der fortæller spilleren, hvad der skete.", 1536, 1024),
                new("Held og færdigheder", "/images/characters/lupp/06-held-og-faerdigheder.png", "LUPP sammenligner tilfældighed med timing, præcision og andre færdigheder i spil.", 1536, 1024),
                new("Spin en spilidé", "/images/characters/lupp/07-spin-en-spilide.png", "LUPP kombinerer gameplay, controller og målgruppe for at finde flere forskellige spilidéer.", 1536, 1024),
                new("Mini-GDD", "/images/characters/lupp/09-mini-gdd.png", "LUPP samler spilidé, spiller, regler, gameplay loop, styring, feedback og første version i et mini-GDD.", 1536, 1024),
                new("Præsentation og feedback", "/images/characters/lupp/10-praesentation-og-feedback.png", "LUPP viser sin idé, lytter til feedback og retter den til før næste afprøvning.", 1536, 1024),
                RuneRun("spillets-byggesten", "Spillets byggesten", "Rune Runs lilla figur viser forskellen på spillets mål, regler, mekanikker, spilrum, tilstand og visning."),
                RuneRun("core-loop", "Rune Runs gameplay loop", "Den lilla figur finder en rune, bevæger sig hen til den, samler den op og vælger den næste."),
                RuneRun("valg", "To veje – ét reelt valg?", "To baner viser forskellen på en farveændring og et valg mellem en kort, risikabel rute og en længere, sikker vej."),
                RuneRun("double-half", "Fordobl eller halvér", "Den lilla figur løber den samme strækning med halv fart, normal fart og dobbelt fart."),
                RuneRun("skill", "Færdighed og præcision", "Den lilla figur planlægger en rute på kortet og udfører den gennem en smal passage."),
                RuneRun("puzzle-door", "Find nøglen, åbn vejen", "Den lilla figur ser en låst dør, følger sporet til nøglen og får adgang til en ny vej."),
                RuneRun("information", "Kendt, skjult eller tilfældigt?", "Et skakbræt, den lilla figur bag et sænke slagskibe-bræt og et terningkast viser tre typer information."),
                RuneRun("signals", "Mulighed, signal og feedback", "Den lilla figur opdager en åben passage. En pil viser vejen, og runetælleren bekræfter, at runen er samlet op."),
                RuneRun("puzzle", "Sådan løser spilleren en gåde", "Den lilla figur undersøger en mur, prøver en vej rundt og når portalen."),
                RuneRun("06-resource-loop", "Ét boost – hvornår bruger du det?", "Den lilla figur har én opladning, bruger den til at løbe hurtigt og må derefter vente til næste runde.", 1774, 887),
                RuneRun("time-score", "Hvad er omvejen værd?", "Den lilla figur vælger mellem en direkte vej til portalen og en omvej, hvor der kan samles point."),
                RuneRun("random-output", "Samme gennemsnit – ny oplevelse", "Den lilla figur bruger boost. Fast udfald giver to, mens terningen kan give ét eller tre."),
                RuneRun("strategy", "Plan, tilpasning og timing", "Den lilla figur lægger en plan, tilpasser den ved en rullende sten og sætter farten op, da vejen åbner sig."),
                RuneRun("flow", "Udfordringen skal passe til spilleren", "Tre baner viser den lilla figur på en let bane, en passende udfordring og en bane med mange farer."),
                RuneRun("design-wheel", "Tre designgreb – frit tema", "Den lilla lerfigur peger på et hjul med skjult information, tidspres samt risiko og belønning.")
            ]
        },
        new("vatson", "Vatson", "Digital guide til automation og teknologi", "VATek · Eksternt univers", false,
            "Den nysgerrige digitale guide til VATeks værktøjer, undervisningsmaterialer og teknologiske idéer.",
            "Vatson hjælper dig med at finde vej i VATeks værktøjer og viden. Han introducerer digitale læringsværktøjer og undervisningsmaterialer og hjælper med at skabe virksomhedsfortællinger, hvor fagligheden kan prøves af. Hans verden handler om at undersøge teknologi, stille spørgsmål og omsætte idéer til noget, man kan arbejde med.",
            ["VATek", "Teknologiforståelse", "Prototyper"],
            [new("Portræt", "/images/characters/vatson/vatson.webp", "Vatson, en lille hvid robot med et turkis skærmansigt og en åben ringmappe")],
            [new("Et andet hjemsted", "Vatson hører til VATek, som er Videnscenter for Automation og Teknologis digitale univers. VATek.dk og Videnscenterportalen er andre hjemmesider end LUP. Kasper arbejder ved videnscenteret. På Videnscenterportalen finder du centerets undervisningsmaterialer, aktiviteter og nyheder."),
             new("En nysgerrig værkstedsvært", "Som karakter er Vatson en nysgerrig og imødekommende værkstedsvært. Ringmappen er fuld af materialer, og næsten enhver løs idé får ham til at sige: Det kan vi da bygge en lille prototype af! Han stiller spørgsmål og inviterer dig til at undersøge, afprøve og bygge videre."),
             new("Fra viden til afprøvning", "Vatson viser vej mellem digitale værktøjer, undervisningsmaterialer og praktiske aktiviteter. I Virk som/lig hed hjælper han underviseren med at skabe fiktive virksomheder som ramme for elevernes faglige undersøgelser."),
             new("På besøg i LUP", "Her på LUP kan du møde Vatson som gæst og bruge hans emojis i tekst og callouts i editoren. Han kan vinke, få en idé og give en tommel op. Hans eget univers og værktøjer finder du hos VATek.")],
            [new("Besøg VATek.dk", "https://vatek.dk/", true, false),
             new("Find materialer på Videnscenterportalen", "https://videnscenterportalen.dk/vat/", true, false),
             new("Mød Gummianden", "/characters/gummianden", false, false)])
        {
            Reactions = VatsonEmojiCatalog.All,
            IllustrationsLabel = "infografikker",
            IllustrationsDescription = "Følg signalet gennem et transportbånd, og brug målinger til at forbedre prototypen.",
            Illustrations =
            [
                new("Fra sensor til handling", "/images/characters/vatson/teaching/fra-sensor-til-handling.png",
                    "Vatson viser en sensor, en PLC og en motor. Pile viser signalets vej fra sensoren gennem PLC'en til motoren.", 1536, 1024)
                {
                    Preview = "/images/characters/vatson/teaching/fra-sensor-til-handling.webp",
                    Stage = "Automatisering",
                    Summary = "Sensoren registrerer en kasse. PLC'en læser inputtet og kører programmet, som kan aktivere motoren via et udgangssignal.",
                    Explanation = ["Prøv selv i en simulator. Lad motoren starte, når sensoren registrerer kassen. Skift sensorens input fra 0 til 1, og følg, hvordan PLC'ens udgang ændrer sig."],
                    Sources = [new("Siemens · PLC'ens cyklus", "https://support.industry.siemens.com/cs/attachments/109978364/S7-200_SMART_system_manual_en-US.pdf", true, false)]
                },
                new("Byg, mål og forbedr", "/images/characters/vatson/teaching/byg-maal-og-forbedr.png",
                    "Vatson viser et modeltransportbånd, en måling med stopur og en ny udgave med en ekstra styreskinne.", 1536, 1024)
                {
                    Preview = "/images/characters/vatson/teaching/byg-maal-og-forbedr.webp",
                    Stage = "Prototyper",
                    Summary = "Mål, hvor ofte kassen kommer helt frem på transportbåndet. Tilføj én styreskinne, og prøv igen under samme forhold.",
                    Explanation = ["Prøv selv. Kør kassen ti gange før og ti gange efter ændringen med samme hastighed og startposition. Notér antal vellykkede ture og tiden for hver kasse, der kommer frem. Hvad ændrede sig?"]
                }
            ],
            LargeReactionPreviews = true,
            ReactionsDescription = "Alle Vatsons emojis i stor visning – fra vinken og kaffepause til PLC, VR og værkstedsbesøg. Åbn en original i fuld størrelse, eller hent den som PNG.",
            Scenes = OutfitScenes("vatson",
                "Vatson svæver ved en oplyst disk i marineblå smokingvest og turkis butterfly og løfter den ene griber til hilsen.",
                "Vatson svæver i en koralfarvet blomsterskjorte på en veranda med havudsigt. Hans turkise ringbind står på en stol.")
        },
        new("gummianden", "Gummianden", "Talende undervisningsmakker · Debugging", "VATek · Fejlfinding", false,
            "Den gule gummiand, der lytter, når koden driller, og hjælper dig med at finde, hvor den går galt.",
            "Gummianden har én fast vane: Den beder dig forklare, hvad du forventede, før den spørger, hvad der faktisk skete. På LUP kan du se den skifte mellem striktrøje, detektivfrakke, forklæde, flyverhjelm og nattevagtens læsebriller, alt efter hvad fejlen kræver. Vil du forklare din egen kode højt, kan du tale med anden i AI-værktøjet hos Videnscenter for Automation og Teknologi (VATek).",
            ["Rubber duck debugging", "Breakpoints", "Fejlfinding", "VATek"],
            [new("Lyttemakkeren", "/images/characters/gummianden/lyttemakkeren.webp", "En rund gul gummiand med orange næb, terrakottafarvet cardigan og en vinge løftet til hovedet for at lytte"),
             new("Spordetektiven", "/images/characters/gummianden/spordetektiven.webp", "Gummianden i detektivfrakke med en lup, en notesbog og tre spor lagt ud foran sig"),
             new("Værkstedsanden", "/images/characters/gummianden/vaerkstedsanden.webp", "Gummianden med beskyttelsesbriller i panden og en skruetrækker ved en lille turkis testboks"),
             new("Testpiloten", "/images/characters/gummianden/graensetestpiloten.webp", "Gummianden i flyverhjelm og rødt halstørklæde afprøver et håndtag med tre stillinger"),
             new("Logvagten", "/images/characters/gummianden/logvagten.webp", "Gummianden på nattevagt med læsebriller, en lille lampe og en udskrift af loggen"),
             new("VATek-ikon", "/images/characters/gummianden/portrait.png", "VATeks originale gule gummiand med orange næb og en lille tot på turkis baggrund")],
            [new("Forklar det højt", "Fortæl anden, hvilket input du gav programmet, hvad du forventede, og hvad der skete. Gå gennem én linje ad gangen. Hvor er den første linje, hvor programmets opførsel afviger fra din forklaring?"),
             new("Stop, kig og tag næste skridt", "Sæt et breakpoint på en linje lige før den mistænkte ændring, og kør programmet med en debugger. Når programmet stopper, kan du sammenligne variablernes værdier med din forventning. Kør én linje videre, og se, hvilken værdi der ændrer sig."),
             new("Find en fejl, du kan vise frem", "Værkstedsanden fjerner alt, der ikke skal til for at udløse fejlen. Testpiloten prøver tomt input og de værdier, der ligger lige på grænsen. Når fejlen er rettet, bruger de det samme lille eksempel til at skrive en test."),
             new("Tal med anden hos VATek", "I VATeks værktøj stiller den talende and opfølgende spørgsmål og giver små ledetråde. Underviseren kan vælge, hvad eleverne skal øve, tilføje egne materialer og dele anden via link eller pinkode.")],
            [new("Se undervisningsbillederne", "/characters/gummianden#character-gallery-title", false, false),
             new("Se animationerne", "/characters/gummianden#character-animations-title", false, false),
             new("Åbn Gummianden hos VATek", "https://gummianden.vatek.dk/", true, false),
             new("Sådan virker Gummianden", "https://gummianden.vatek.dk/info", true, false),
             new("Besøg VATek.dk", "https://vatek.dk/", true, false),
             new("Mød Vatson", "/characters/vatson", false, false)])
        {
            Portrait = new("Lyttemakkeren", "/images/characters/gummianden/portrait-transparent.webp", "En rund gul gummiand med orange næb, terrakottafarvet cardigan og en vinge løftet til hovedet for at lytte"),
            Illustrations = DuckTeachingMaterials.Illustrations,
            IllustrationsLabel = "infografikker",
            IllustrationsDescription = "Følg en fejl fra det første symptom til en test, der kan fange den næste gang. Find en infografik om fx breakpoints, variabler eller logs, og fold forklaringen ud for at prøve eksemplet i C#.",
            AnimationSubject = "debugging",
            Animations = DuckMotionMaterials.Animations,
            Reactions = ReactionsFor("gummianden"),
            LargeReactionPreviews = true,
            ReactionsDescription = "Gummiandens reaktioner, fra det første »hmm« til testen, der endelig går grøn. Søg efter et motiv, åbn originalen, eller hent den som transparent PNG. Du finder også emojierne i LUPs editor.",
            ScenesDescription = "Besøg lyttekammeratens studie, detektivens sporvæg, testpilotens prøvebane og logvagtens natbord. Åbn et billede i fuld størrelse, eller hent det som PNG.",
            Scenes = [..DuckMotionMaterials.Scenes, ..OutfitScenes("gummianden",
                "Gummianden i turkis fløjlsjakke og butterfly lytter med en vinge ved kinden i en lampelyst bogstue.",
                "Gummianden i koralfarvet hawaiiskjorte sidder i en fletstol på en veranda med udsigt over havet.")]
        },
        new("raymond", "Raymond", "Professor Codd · SQL-underviser", "SQL-H1", false,
            "Den blå elefantprofessor, der hjælper dig med SQL, relationer og databaser.",
            "Raymond hedder egentlig Raymond Stonebraker Codd, men du må gerne kalde ham Professor Codd. Han er den venlige SQL-underviser fra SQL-H1 og hjælper dig med at forstå databaser ét skridt ad gangen.",
            ["SQL", "PostgreSQL", "Rolige forklaringer"],
            [new("Portræt", "/images/characters/raymond/neutral.webp", "Raymond, en venlig blå elefantprofessor med runde bronzebriller"),
             new("SQL-underviser", "/images/characters/raymond/professor.webp", "Professor Codd som SQL-underviser"),
             new("Festtøj", "/images/characters/raymond/fancy.webp", "Raymond i sit fine festtøj"),
             new("Sommerferie", "/images/characters/raymond/summer-holiday.webp", "Raymond i sommertøj, klar til ferie")],
            [new("Forstå din SQL", "Raymond forklarer forespørgsler, relationer og fejl med små, konkrete eksempler. Han giver gradvise hints, så du selv kan finde frem til løsningen."),
             new("En professor med historie", "Hans fulde navn hylder databasepionererne Raymond Boyce, Michael Stonebraker og Edgar F. Codd. Du møder ham på SQL-H1, hvor SQL og PostgreSQL er i centrum.")],
            [new("Mød Raymond på SQL-H1", "https://sql.mercantec.tech", true, false), new("Udforsk databaser", "/subjects/database", false, false)])
        {
            Illustrations = InfographicsFor("raymond"),
            IllustrationsLabel = "infografikker",
            IllustrationsDescription = "16 infografikker med Raymond om Databaseprogrammering, fag 16474. Serien introducerer alle 24 målpinde på H1, H2 og H3. Find et emne, læs forklaringen, eller hent en PNG til undervisningen. Eksemplerne bruger PostgreSQL og SQL-H1's cafédata; ORM og dokumentdatabaser udvider emnerne til H2 og H3.",
            Animations =
            [
                new("join-tables", "Forbind tabeller", "JOIN · Relationer", "Raymond viser vejen mellem to tabeller. Med en fælles nøgle kan en JOIN samle data, der hører sammen.",
                    "/images/characters/raymond/animations/join-tables.gif", "/images/characters/raymond/animations/join-tables.png", "Raymond forbinder to datatabeller med sin pegepind og følger de matchende nøgler.", 512, 512),
                new("sort-rows", "Sæt rækkerne i orden", "ORDER BY · Sortering", "Raymond ordner rækkerne efter deres værdi. ORDER BY bestemmer rækkefølgen i resultatet; data i tabellen bliver ikke flyttet.",
                    "/images/characters/raymond/animations/sort-rows.gif", "/images/characters/raymond/animations/sort-rows.png", "Raymond flytter nummererede rækkekort, så de ender i rækkefølgen et, to, tre.", 512, 512),
                new("find-row", "Find den manglende række", "WHERE · Undersøg data", "Raymond tager luppen frem, når en række mangler. Tjek først dine filtre: Matcher værdien, og bliver rækken udeladt af din WHERE-betingelse?",
                    "/images/characters/raymond/animations/find-row.gif", "/images/characters/raymond/animations/find-row.png", "Raymond holder en lup, undersøger en datatabel og peger på den tomme række.", 512, 512)
            ],
            Reactions = ReactionsFor("raymond"),
            LargeReactionPreviews = true,
            ReactionsDescription = "48 emojis og reaktioner med professoren – fra hverdagsfølelser og opmuntring til nøgler, forespørgsler og sikre databaser. Find et motiv, åbn originalen, eller hent den som PNG.",
            Scenes =
            [
                new("Biblioteket", "/images/characters/raymond/scenes/library.png", "Raymond læser i et hyggeligt træbibliotek med bøger og varmt lampelys.", 1536, 1024),
                new("Kodecaféen", "/images/characters/raymond/scenes/cafe.png", "Raymond arbejder med sin laptop og kaffe ved et cafévindue på en regnfuld aften.", 1536, 1024),
                new("Databaseobservatoriet", "/images/characters/raymond/scenes/observatory.png", "Raymond undersøger stjernehimlen fra et fantasifuldt rumobservatorium med teleskop og datakonstellationer.", 1536, 1024),
                new("Mysteriet om den tabte række", "/images/characters/raymond/scenes/detective-study.png", "Raymond undersøger et ufarligt SQL-mysterium med lup, sagsmappe og et opslag med spor.", 1536, 1024),
                ..OutfitScenes("raymond",
                    "Raymond i mørk smoking og bronzebriller løfter en espressokop i et varmt oplyst bibliotek.",
                    "Raymond i bladtrykt skjorte og bronzebriller holder sin stråhat på en veranda ved havet.")
            ]
        },
        new("bilbo", "Bilbo Backend", "Underviser i backendprogrammering", "C# · ASP.NET Core · EF Core", false,
            "Byg et API til Bilbos syltetøjsbod, og følg en bestilling fra HTTP-kaldet gennem C#-koden til databasen.",
            "Bilbo Backend driver en syltetøjsbod i Herredet. Han går barfodet, har grøn fløjlsvest på og fører nøje regnskab med hver portion brombærsyltetøj. Da en gæst trykkede to gange på Bestil, sendte Bilbo to glas. Nu tager et API i ASP.NET Core imod bestillinger, EF Core opdaterer lageret i databasen, og en test sender samme bestilling to gange. Som Bilbo siger: »Du må gerne bestille to glas. Jeg vil bare være sikker på, at det var med vilje.«",
            ["Backend", "C#", "ASP.NET Core", "Minimal APIs", "EF Core", "LINQ", "Idempotens", "Integrationstest"],
            [new("Bodmesteren", "/images/characters/bilbo/portrait.webp", "Bilbo i grøn fløjlsvest med et glas brombærsyltetøj, en bestillingsseddel og bare, behårede fødder"),
             new("Ordresedlen", "/images/characters/bilbo/ordresedlen.webp", "Bilbo gennemgår en bestillingsseddel med en blyant"),
             new("Datamodellen", "/images/characters/bilbo/datamodellen.webp", "Bilbo holder en tegning, hvor et syltetøjsglas, en kvittering og et brombær er forbundet"),
             new("Lagerkonflikten", "/images/characters/bilbo/lagerkonflikt.webp", "Bilbo står med det sidste glas syltetøj og to bestillingssedler"),
             new("Fejlsporet", "/images/characters/bilbo/fejlspor.webp", "Bilbo undersøger sin logbog med en messinglup")],
            [new("Byg bodens API", "Start med en rute i ASP.NET Core, der læser en bestilling fra JSON. Brug en DTO til at beskrive input, validér antallet af glas i C# og returnér en statuskode, der passer til resultatet."),
             new("Ordren og det sidste glas", "EF Core forbinder C#-modellen med tabellerne. Bilbo bruger migrationer til at ændre skemaet og LINQ til at hente de felter, han skal vise. Når en ordre oprettes, gemmer han ordren og lagertrækket samlet og håndterer konflikten, hvis to kunder vil have det sidste glas."),
             new("To sedler, ét glas", "Hvis forbindelsen ryger, kan klienten prøve igen med samme idempotensnøgle. Bilbo bruger en unik nøgle i databasen, så en gentaget bestilling kan finde den eksisterende ordre. Han kontrollerer, at indholdet passer til den oprindelige bestilling."),
             new("Find spor i koden", "Bilbo bruger adgangskontrol til at afgrænse, hvem der må se en ordre. Han følger ét spor-id i loggen og skriver integrationstests, der tjekker både HTTP-svaret og ændringen i databasen.")],
            [new("Se undervisningskortene", "/characters/bilbo#character-gallery-title", false, false),
             new("Se animationerne", "/characters/bilbo#character-animations-title", false, false),
             new("Se H2-forløbet", "/courses/template/h2", false, false),
             new("Mød Raymond og databaserne", "/characters/raymond", false, false),
             new("Mød Docker og deployment", "/characters/whale", false, false)])
        {
            Illustrations = BilboTeachingMaterials.Illustrations,
            IllustrationsLabel = "infografikker",
            IllustrationsDescription = "Byg Bilbos bestillings-API trin for trin. De 16 kort har forklaringer, kodeeksempler, øvelser og links til Microsofts dokumentation om C#, ASP.NET Core og EF Core.",
            AnimationSubject = "C# og EF Core",
            Animations = BilboMotionMaterials.Animations,
            Reactions = ReactionsFor("bilbo"),
            LargeReactionPreviews = true,
            ReactionsDescription = "48 transparente emojis med Bilbo til kode, bestillinger og en god portion brombærsyltetøj. Søg efter et motiv, hent en PNG, eller brug emojierne i LUPs editor.",
            ScenesDescription = "Besøg syltetøjsboden i Herredet, og se, hvordan Bilbo klæder sig til Fancy Friday og Hawaii-onsdag. Åbn billederne i fuld størrelse, eller hent dem som PNG.",
            Scenes = BilboMotionMaterials.Scenes
        },
        new("chameleon", "Kamæleonen", "Ekspert og underviser i Machine Learning", "Machine Learning · Data og modeller", false,
            "Den grønne violinbygger, der lærer dig at finde mønstre, afprøve modeller og stille gode spørgsmål til data.",
            "Kamæleonen er LUPs ekspert i Machine Learning. Han forklarer data, træning og forudsigelser med små, konkrete eksempler og hjælper dig med at undersøge, om en model også virker på nye data. Han er violinbygger oplært i Italien, men spiller selv banjo. I værkstedet og undervisningen arbejder han på samme måde: observer, justér lidt, afprøv, og lyt efter det, der stadig skurrer.",
            ["Machine Learning", "Nysgerrig håndværker", "Violinbygger · Banjo"],
            [new("Violinbygger", "/images/characters/chameleon/portrait.webp", "Kamæleonen med grønne skæl, orange kam, brunt læderforklæde, ufærdig violin og stemmegaffel"),
             new("Underviser", "/images/characters/chameleon/teacher.webp", "Kamæleonen underviser med enkle eksempelkort og et diagram"),
             new("Banjo", "/images/characters/chameleon/banjo.webp", "Kamæleonen med sin banjo og sit velkendte læderforklæde"),
             new("På feltarbejde", "/images/characters/chameleon/fieldwork.webp", "Kamæleonen undersøger sine omgivelser med en feltnotesbog")],
            [new("Hvorfor en kamæleon?", "Tilpasning er hans metafor for at være nysgerrig på nye data. En trænet model ændrer sig dog ikke automatisk, når den ser et nyt eksempel. Han undersøger først data og kvalitet og beslutter derefter, om der er brug for ændringer eller ny træning."),
             new("Lær mønstret, ikke facitlisten", "Hans motto er: En god model tilpasser sig. En dårlig model husker bare træningsdata. Han bruger det til at forklare generalisering og overfitting: En model skal vurderes på eksempler, der ikke blev brugt til at træne eller vælge den."),
             new("Italiensk håndværk, bluegrass i pausen", "Han lærte at bygge violiner i Italien og kan bruge en eftermiddag på en enkelt trækurve. Når limen tørrer, finder han banjoen frem. Han samler på stemmegafler, nynner bluegrass og kalder en god forklaring for noget, der klinger rigtigt."),
             new("Rolig, præcis og villig til at ombestemme sig", "Han spørger gerne: Hvad så modellen, og hvad har vi endnu ikke vist den? Fejl er spor, der skal undersøges. Han hjælper med klassifikation, regression, klynger, datalækage, metrikker, skævheder og ansvarlig brug af modeller.")],
            [new("Se billeder og materialer i Oversigt", "/library?category=characters", false, false),
             new("Mød Raymond og databaserne", "/characters/raymond", false, false)])
        {
            Portrait = new("Violinbygger", "/images/characters/chameleon/portrait-transparent.webp", "Kamæleonen med grønne skæl, orange kam, brunt læderforklæde, ufærdig violin og stemmegaffel"),
            Illustrations = InfographicsFor("chameleon"),
            IllustrationsLabel = "infografikker",
            IllustrationsDescription = "16 infografikker om Machine Learning: fra data, features og træning til generalisering, evaluering, datadrift og ansvarlig brug. Søg efter et emne, læs forklaringen med faglige kilder, eller hent den originale PNG.",
            AnimationSubject = "Machine Learning",
            Animations =
            [
                new("learn-pattern", "Find mønstret", "Klassifikation · Nye eksempler", "Kamæleonen grupperer eksempler og prøver derefter et nyt blad. Modellen skal kunne bruge et mønster på nye data.",
                    "/images/characters/chameleon/animations/learn-pattern.gif", "/images/characters/chameleon/animations/learn-pattern.png", "Kamæleonen sorterer bladkort efter form og undersøger et nyt eksempel.", 512, 512),
                new("improve-model", "Små skridt mod en bedre model", "Træning · Fejl og justering", "Kamæleonen justerer en model og sammenligner dens forudsigelser med eksemplerne. En pæn kurve alene viser ikke, om modellen virker på nye data.",
                    "/images/characters/chameleon/animations/improve-model.gif", "/images/characters/chameleon/animations/improve-model.png", "Kamæleonen peger på en linje, som justeres tættere på fire datapunkter.", 512, 512),
                new("detect-drift", "Når nye data ændrer sig", "Datadrift · Undersøg før du retter", "Nye data kan se anderledes ud end træningsdata. Undersøg ændringen og mål kvaliteten, før du beslutter, om modellen skal trænes igen.",
                    "/images/characters/chameleon/animations/detect-drift.gif", "/images/characters/chameleon/animations/detect-drift.png", "Kamæleonen opdager orange datapunkter uden for en kendt grøn gruppe og undersøger dem.", 512, 512)
            ],
            Reactions = ReactionsFor("chameleon"),
            LargeReactionPreviews = true,
            ReactionsDescription = "48 transparente emojis og reaktioner med Kamæleonen: varme hverdagsudtryk, opmuntring, Machine Learning og små glimt fra violin- og banjoværkstedet. Søg efter et motiv, åbn originalen, eller hent en PNG.",
            ScenesDescription = "Kom med i det italienske violinværksted, til banjo i aftensolen, på datajagt i drivhuset og ind i undervisningsstudiet. Åbn billederne i stor størrelse, eller hent dem som PNG.",
            Scenes =
            [
                new("Violinbyggerens værksted", "/images/characters/chameleon/scenes/workshop.png", "Kamæleonen bygger en violin i et varmt italiensk håndværkerværksted.", 1536, 1024) { Preview = "/images/characters/chameleon/scenes/workshop.webp" },
                new("Banjo i aftensolen", "/images/characters/chameleon/scenes/banjo-evening.png", "Kamæleonen spiller banjo i en rolig stund ved solnedgang.", 1536, 1024) { Preview = "/images/characters/chameleon/scenes/banjo-evening.webp" },
                new("Data i drivhuset", "/images/characters/chameleon/scenes/data-garden.png", "Kamæleonen undersøger planter og eksempler med sin notesbog i et lyst drivhus.", 1536, 1024) { Preview = "/images/characters/chameleon/scenes/data-garden.webp" },
                new("Læringsværkstedet", "/images/characters/chameleon/scenes/teaching-studio.png", "Kamæleonen forklarer grupper og mønstre med enkle farvede datapunkter i et lyst undervisningsstudie.", 1536, 1024) { Preview = "/images/characters/chameleon/scenes/teaching-studio.webp" },
                ..OutfitScenes("chameleon",
                    "Kamæleonen i flaskegrøn fløjlsjakke og kobberfarvet butterfly stemmer sin banjo i en lille koncertsal.",
                    "Kamæleonen i en koralfarvet blomsterskjorte spiller banjo på en træterrasse ved havet.")
            ]
        },
        new("knud", "Knud Kernal", "Opfinder og Linux-underviser", "Igloen /home/knud", false,
            "Tag plads ved Knuds terminal. Find din første fil, læs en log og få gang i temperaturmåleren under isen.",
            "Knud Thompson Ritchie Tanenbaum Torvalds Kernal har bygget et tastatur, der selv går hen til eleven. »Du taster. Jeg sidder lige her.« I hans iglo lærer du Linux fra den første kommando til drift af en server. Viser måleren pludselig 99 °C, får du først et højt NOOT NOOT! Så undersøger I loggen og tjekker, om målingen kan passe.",
            ["Linux", "Ubuntu Server", "Debian", "Operativsystemer"],
            [new("Knud", "/images/characters/knud/portrait.webp", "Knud i hvid kittel og med små guldbriller rækker sin hjemmelavede terminal frem."),
             new("Opfinderen", "/images/characters/knud/opfinder.webp", "Knud tegner en computer med støvler ved tegnebordet."),
             new("NOOT NOOT!", "/images/characters/knud/noot.webp", "Knuds næb bliver til en tragt, og brillerne flyver i vejret."),
             new("Natroden", "/images/characters/knud/natroden.webp", "Knud i øjenmaske og blågrøn kappe holder et netværksstik op mod månen.")
             {
                 Persona = "Natroden · Igloens hemmelige nattevagt",
                 Story = "Da lyset slukker, vender Knud kitlen på vrangen. En kappe folder sig ud, og Natroden lister ind mellem serverne. »Jeg kan høre en fejl,« hvisker han. Kappen sidder fast i en blæserrist. Før du bruger sudo, så prøv hans første trick. Skriv whoami for at se, hvilken bruger du arbejder som. Måske har du allerede den adgang, du skal bruge."
             }],
            [new("Hvorfor har Knud fire mellemnavne?", "I 1969 begyndte Ken Thompson og Dennis Ritchie arbejdet med Unix på Bell Labs. Ritchie udviklede også sproget C. I dag kan du stadig følge Unix-idéen om ét samlet mappetræ fra roden / ned til /home/knud.")
             { Source = new("Thompson og Ritchie hos Computer History Museum", "https://computerhistory.org/profile/ken-thompson/", true, false) },
             new("1983 · Værktøjet i lommen", "Richard Stallman annoncerede GNU, et projekt for et frit styresystem. På Ubuntu Server og Debian kan du skrive ls --version. Kig efter GNU coreutils. Programmet ls viser dig mappens indhold og beder kernen om hjælp til at læse det.")
             { Source = new("Den første GNU-meddelelse", "https://www.gnu.org/gnu/initial-announcement.html", true, false) },
             new("1987 · Et styresystem, man kan skille ad", "Andrew S. Tanenbaum udviklede MINIX til sin lærebog om operativsystemer. Studerende kunne læse koden og undersøge, hvordan systemet fordeler arbejdet mellem programmer. Det er ham, Knud har sit tredje mellemnavn fra.")
             { Source = new("Tanenbaum om MINIX som undervisningssystem", "https://research.vu.nl/ws/files/74102263/11021#page=9", true, false) },
             new("1991 · Linus og Linux-kernen", "Linus Torvalds brugte selv MINIX, før han begyndte på Linux-kernen. Knuds sidste mellemnavn og runde briller er en hilsen til Linus. Prøv uname -r for at se versionen af din kerne. På engelsk hedder den kernel. Kun pingvinen hedder Kernal.")
             { Source = new("Linus Torvalds hos Computer History Museum", "https://computerhistory.org/profile/linus-torvalds/", true, false) }],
            [new("Lær Linux med Knud", "/characters/knud#character-gallery-title", false, false),
             new("Se Knud og Linus", "/characters/knud#character-scenes-title", false, false)])
        {
            Illustrations = InfographicsFor("knud"),
            IllustrationsLabel = "infografikker",
            IllustrationsDescription = "Begynd med en tom terminal på Ubuntu Server eller Debian. Følg temperaturerne i igloen gennem 14 Linux-øvelser og to indblik i operativsystemet. Åbn en forklaring for at se kommandoer og kilder.",
            AnimationSubject = "Linux og fejlfinding",
            Animations =
            [
                new("echo", "Ekko i igloen", "Terminal · Standardoutput", "Skriv echo NOOT NOOT i terminalen. Du får ordene tilbage på skærmen. Lyden må Knud selv levere.",
                    "/images/characters/knud/animations/echo.gif", "/images/characters/knud/animations/echo.png", "Knud spærrer øjnene op og trutter med næbbet, så brillerne flyver.", 512, 512),
                new("temperatur", "99 °C under isen", "Målinger · Log", "Læs de tre sidste målinger med tail -n 3 ~/iglo/temperatur.csv. Hvad viser linjerne lige før og efter den høje temperatur?",
                    "/images/characters/knud/animations/temperatur.gif", "/images/characters/knud/animations/temperatur.png", "Knud undersøger termometeret med en lup, da temperaturen stiger og falder igen.", 512, 512),
                new("forbindelse", "Natroden følger kablet", "Netværk · Forbindelse", "Hvad viser ip link før og efter, at kablet er sat i? Et fysisk link er første spor. Hvordan ville du tjekke, om målingerne også når frem?",
                    "/images/characters/knud/animations/forbindelse.gif", "/images/characters/knud/animations/forbindelse.png", "Natroden finder et løst stik. Lampen skifter fra rød til grøn, da han sætter det i.", 512, 512)
            ],
            Reactions = ReactionsFor("knud"),
            LargeReactionPreviews = true,
            ReactionsDescription = "Søg blandt 48 reaktioner fra værkstedet under isen. Prøv NOOT eller Natroden, og brug din favorit i dine noter.",
            ScenesDescription = "To fantasimøder med Linus Torvalds, en gående computer og en nattevagt med kappe. Knud lægger også kitlen til Fancy Friday og Hawaii-onsdag.",
            Scenes =
            [
                OutfitScene("knud", "linus-1991", "Helsinki, 1991", "Knud balancerer med disketter, mens en ung Linus Torvalds arbejder ved sin computer. Tegnet fantasiscene."),
                OutfitScene("knud", "linus-driver", "Hvor sidder driveren?", "Linus Torvalds viser et grafikkort frem. Knud leder efter driveren med lup i en tænkt forelæsning."),
                OutfitScene("knud", "skridt", "En computer på egne ben", "Knud afprøver en gående computer med pedaler og et par solide sko."),
                OutfitScene("knud", "nattevagt", "Natroden på sporet", "Med en lommelygte i vingen opdager Natroden, at hans kappe sidder fast i en blæserrist."),
                ..OutfitScenes("knud",
                    "Knud i smoking og gul butterfly danser med en mekanisk grammofon.",
                    "Knud i rød hawaiiskjorte prøver en terminal bygget af en kokosnød.")
            ]
        },
        new("uptimedaddy", "UptimeDaddy", "Kongen af oppetid", "Driftsslottet · Monitorering og logning", false,
            "Følg en alarm fra den første langsomme forespørgsel til det øjeblik, hvor brugerne igen kan åbne siden.",
            "Øverst i Driftsslottet står en trone af servere. Herfra holder UptimeDaddy øje med svartiderne i hele riget. Når en alarm lyder, sætter han kaffekoppen fra sig og spørger: »Hvornår virkede det sidst?« Sammen følger I sporene i målingerne og i tjenestens log. Daniel har skabt det originale design af UptimeDaddy.",
            ["Oppetid", "Monitorering", "Logging", "HTTP", "Fejlsøgning"],
            [new("Kongen", "/images/characters/uptimedaddy/portrait.webp", "UptimeDaddy byder velkommen med guldkrone, briller, sort overskæg og slips."),
             new("Svartid", "/images/characters/uptimedaddy/monitorering.webp", "UptimeDaddy peger på en spids i svartidskurven."),
             new("På sporet", "/images/characters/uptimedaddy/loganalyse.webp", "UptimeDaddy finder et rødt 503-svar med sit forstørrelsesglas."),
             new("I drift", "/images/characters/uptimedaddy/tilbage-i-drift.webp", "UptimeDaddy hæver kaffekoppen ved en server med grønne lys.")],
            [new("En langsom syltetøjsbod", "En bestilling hos Bilbo plejer at tage 200 millisekunder. Nu tager den tre sekunder, selvom serveren stadig svarer. UptimeDaddy beder dig finde det første langsomme svar og undersøge, hvor mange kunder der ventede."),
             new("Hvem så fejlen først?", "UptimeDaddy har set et HTTP 503-svar. Bilbo har en log fra sin tjeneste. Sammenlign tidszone, tidspunkt og den kaldte adresse, før I konkluderer, at de to spor hører sammen."),
             new("Kaffetesten", "Når lampen lyser grønt, vil kongen gerne have sin kaffe tilbage. Men først skal du gentage den bestilling, som fejlede, og se, om svartiden holder sig normal over flere målinger.")],
            [new("Besøg UptimeDaddy", "https://uptimedaddy.mercantec.tech/", true, false),
             new("Se de 16 infografikker", "/characters/uptimedaddy#character-gallery-title", false, false)])
        {
            Illustrations = InfographicsFor("uptimedaddy"),
            IllustrationsLabel = "infografikker",
            IllustrationsDescription = "Undersøg monitorering, logning og drift i 12 infografikker. De sidste fire viser, hvordan du bruger UptimeDaddy til at følge en tjeneste.",
            AnimationSubject = "monitorering og drift",
            Animations =
            [
                new("response", "Når svartiden stiger", "Monitorering · Svartid", "Følg kurven. Hvornår begynder brugerne at vente længere, og hvor hurtigt falder svartiden igen?",
                    "/images/characters/uptimedaddy/animations/response.gif", "/images/characters/uptimedaddy/animations/response.png", "UptimeDaddy følger en stigning i svartiden på sin skærm.", 512, 512),
                new("inspect", "Find sporet i loggen", "Logning · Fejlsøgning", "Tag tidspunktet fra alarmen med over i loggen. Læs også de linjer, der kom lige før fejlen.",
                    "/images/characters/uptimedaddy/animations/inspect.gif", "/images/characters/uptimedaddy/animations/inspect.png", "UptimeDaddy undersøger en log med et forstørrelsesglas.", 512, 512),
                new("online", "Tilbage i drift", "Drift · Kontrol", "Serveren svarer igen. Hvilken handling ville du gentage for at se, om tjenesten også virker for brugeren?",
                    "/images/characters/uptimedaddy/animations/online.gif", "/images/characters/uptimedaddy/animations/online.png", "UptimeDaddy fejrer med kaffe, da serverens status skifter til grøn.", 512, 512)
            ],
            Reactions = ReactionsFor("uptimedaddy"),
            LargeReactionPreviews = true,
            ReactionsDescription = "Find 48 emojis fra Driftsslottet. Brug dem i LUPs editor, eller hent dem som transparente PNG-filer.",
            ScenesDescription = "Følg kongen på nattevagt, i arkivet og mellem serverne. Selv en konge holder kaffepause og klæder sig på til Fancy Friday og Hawaii-onsdag.",
            Scenes =
            [
                UptimeScene("night-watch", "Nattevagten", "En alarm fanger UptimeDaddys opmærksomhed ved kontrolpulten om natten."),
                UptimeScene("log-trail", "På sporet i arkivet", "UptimeDaddy følger en lang strimmel loglinjer med sin lup."),
                UptimeScene("cable", "Den løse forbindelse", "Kongen undersøger et gult netværkskabel mellem serverne."),
                UptimeScene("coffee", "Første kop efter vagten", "UptimeDaddy brygger kaffe i slottets køkken i morgenlyset."),
                ..OutfitScenes("uptimedaddy",
                    "UptimeDaddy i bordeaux smoking med butterfly i slottets oplyste balsal.",
                    "Kongen i blomstret hawaiiskjorte ved en bærbar computer på stranden.")
            ]
        },
        new("whale", "Docker", "Havnekaptajn · Underviser i DevNet og deployment", "Deploy or die · DevNet", false,
            "Den gamle pukkelhval, der lærer dig at bygge, udrulle og holde øje med containerbaserede applikationer.",
            "Docker har sejlet containerskibe i al slags vejr. Nu underviser den gamle havnekaptajn i Linux, API’er, netværk og udrulning med Docker Compose. Han fører stadig logbog i hånden. Hvis nogen siger »den er nok klar«, lægger han kaffen fra sig og beder om at se målingerne.",
            ["Docker og Compose", "Deploy og drift", "Havnekaptajnen"],
            [new("Havnekaptajnen", "/images/characters/whale/portrait.webp", "Den gamle pukkelhval Docker med sennepsgul hue, blå striktrøje, radio og tidevandsbog"),
             new("På broen", "/images/characters/whale/broen.webp", "Docker holder udkig med en messingkikkert i sin striktrøje og sennepsgule hue"),
             new("Med Kanarien", "/images/characters/whale/vaerksted.webp", "Docker viser sin hjemmelavede slæbebåd med den gule gummiand Kanarien"),
             new("På nattevagt", "/images/characters/whale/natvagt.webp", "Docker holder øje med radioen med runde læsebriller og sin sennepsgule hue")],
            [new("Lasten skal passe til skibet", "På kajen viser kaptajnen, hvordan en Dockerfile bliver til et image, og hvordan det samme image kan køres som en container flere steder. Med Compose samler han de tjenester, netværk og volumes, som applikationen skal bruge."),
             new("Kanarien sejler først", "Han bygger fjernstyrede slæbebåde af sardindåser. Den gule gummiand Kanarien får den nye container først. Kaptajnen holder øje med, om båden holder kursen, før han sender resten af flåden af sted. Det er hans model for en canary-udrulning, hvor en lille del af trafikken prøver den nye version først."),
             new("Ingen sejlads på mavefornemmelse", "Den grønne lampe er kun begyndelsen. Kaptajnen tjekker, om appen svarer som forventet, læser logs og holder øje med fejl og svartider. Hvis noget går galt, ved han, hvilken version der sidst virkede."),
             new("En gammel sejler med faste vaner", "Han samler på tidevandstabeller, drikker kaffen af et bulet emaljekrus og har altid et stykke snor til en fortøjning. Hver ændring får en linje i logbogen, så den næste på vagt kan se, hvad der skete.")],
            [new("Se Deploy or Die-forløbet", "/courses/template/deploy-or-die", false, false),
             new("Se DevNet på Målpinde", "https://maalpinde.lup.dk/vuf/#deploy-or-die", true, false),
             new("Læs om Docker Compose", "https://docs.docker.com/compose/", true, false),
             new("Mød Raymond og databaserne", "/characters/raymond", false, false)])
        {
            Portrait = new("Havnekaptajnen", "/images/characters/whale/portrait-transparent.webp", "Den gamle pukkelhval Docker med sennepsgul hue, blå striktrøje, radio og tidevandsbog"),
            Illustrations = WhaleMaterials.Illustrations,
            IllustrationsLabel = "infografikker",
            IllustrationsDescription = "16 infografikker fra Linux og API-kald til containere, Compose og sikker udrulning. Se koblingen til DevNets syv målpinde, åbn forklaringerne, eller hent billederne som PNG.",
            AnimationSubject = "Docker og deployment",
            Animations = WhaleMaterials.Animations,
            Reactions = ReactionsFor("whale"),
            LargeReactionPreviews = true,
            ReactionsDescription = "Find kaptajnens reaktioner fra kajen og fire motiver om Aspire. Søg efter et motiv, åbn originalen, eller hent en PNG.",
            ScenesDescription = "Følg kaptajnen fra tidevandsbogen ved kajen til værkstedsbordet, badekarrets testhavn og en rigtig containerudrulning. Åbn billederne i fuld størrelse, eller hent dem som PNG.",
            Scenes = [..WhaleMaterials.Scenes, ..OutfitScenes("whale",
                "Docker i mørk jakke, bordeaux butterfly og gul hue løfter et glas i skibets salon med havnen bag koøjet.",
                "Docker i blå hawaiiskjorte med orange blomster og gul hue skubber et miniaturefragtskib gennem det lave vand ved en træbro.")]
        },
        new("bee", "Cyberbien", "Underviser i cybersikkerhed", "Cybersikkerhed · Fra forebyggelse til respons", false,
            "Cyberbien viser, hvordan du beskytter konti, kode og netværk, og hvad du gør, når en alarm går.",
            "Cyberbien underviser i cybersikkerhed fra den første risikovurdering til arbejdet efter en hændelse. Han bygger miniaturebistader af gamle netværksswitche, og i hans øvelsesnet står der altid et glas lokkehonning. Rører nogen det, vil han vide, hvad der skete, før han beslutter, hvad han gør.",
            ["Cybersikkerhed", "Honeypots", "Sikker software", "Netværk og cloud", "Hændelser og respons"],
            [new("Cyberbien", "/images/characters/bee/portrait.webp", "En gul bi i marineblå hættetrøje med gule snore, cyanglødende kodebriller og en tommel i vejret"),
             new("Lokkehonningen", "/images/characters/bee/honeypot.webp", "Cyberbien bærer et glas lokkehonning i en gennemsigtig boks med statuslys"),
             new("På vagt", "/images/characters/bee/logvagt.webp", "Cyberbien holder en tablet og gransker en alarm"),
             new("På sporet", "/images/characters/bee/feltarbejde.webp", "Cyberbien læner sig frem med en lille lup for at undersøge et spor"),
             new("Klar til øvelse", "/images/characters/bee/sikkerhedsoevning.webp", "Cyberbien står med et gennemsigtigt cyanblåt skjold med hængelås")],
            [new("Et glas lokkehonning", "En honeypot efterligner noget, der kan tiltrække uønsket aktivitet. I biens isolerede øvelsesnet er det en lokketjeneste uden rigtige data. Når nogen rører den, kan eleverne undersøge, hvad loggen viser, og afgøre, om der er noget at reagere på."),
             new("Byg flere lag af forsvar", "Begynd med at beslutte, hvad du vil beskytte. Giv hver konto de rettigheder, den skal bruge, adskil dele af netværket, og brug logs og alarmer til at se, om forsvaret virker. Øv også, hvordan du gendanner systemet, hvis noget går galt."),
             new("Når noget summer forkert", "En alarm er anledning til at undersøge. Cyberbien samler spor, afgrænser hændelsen og vælger sammen med holdet, hvad de skal isolere, rette og gendanne. Bagefter gennemgår de, hvad de vil ændre, før det sker igen."),
             new("Tre forskellige roller", "Bæver bygger og tester det blå forsvar. Ræv undersøger svagheder med aftalt tilladelse. Cyberbien samler arbejdet med risiko, forebyggelse, overvågning og håndtering af hændelser i samme øvelse.")],
            [new("Se undervisningsbillederne", "/characters/bee#character-gallery-title", false, false),
             new("Se animationerne", "/characters/bee#character-animations-title", false, false),
             new("Se fagene på Målpinde", "https://maalpinde.lup.dk/", true, false),
             new("Sikkerhed og test", "https://testing.mercantec.tech/", true, false),
             new("Informationssikkerhed og awareness", "https://maalpinde.lup.dk/vuf/#deploy-or-die", true, false),
             new("Mød Bæver", "/characters/beaver", false, false),
             new("Mød Ræv", "/characters/fox", false, false)])
        {
            Illustrations = BeeTeachingMaterials.Illustrations,
            IllustrationsLabel = "infografikker",
            IllustrationsDescription = "Fra phishing, adgang og sikker kode til netværk, cloud, honeypots og hændelseshåndtering. Vælg et emne, læs forklaringen og prøv øvelsen med dit hold.",
            AnimationSubject = "cybersikkerhed",
            Animations = BeeMotionMaterials.Animations,
            Reactions = ReactionsFor("bee"),
            LargeReactionPreviews = true,
            ReactionsDescription = "Cyberbien tjekker en mistænkelig mail, sætter en honeypot ud og fejrer, når testen går grøn. Søg efter et motiv, hent en transparent PNG, eller brug emojierne i LUPs editor.",
            ScenesDescription = "Se Cyberbien ved lokkeserveren, på nattevagt, i testlaboratoriet og under en hændelsesøvelse. Åbn et billede i fuld størrelse, eller hent det som PNG.",
            Scenes = [..BeeMotionMaterials.Scenes, ..OutfitScenes("bee",
                "Cyberbien i marineblå smoking med gylden butterfly præsenterer sit miniaturebistade på en aftenudstilling.",
                "Cyberbien i turkis blomsterskjorte lader en gul drage flyve på en solrig kyststi.")]
        },
        new("bat", "Næsebladet", "Underviser i IoT og embedded", "IoT · Fra signal til handling", false,
            "Næsebladet sender et signal ud og kræver bevis for, at det rigtige svar kom tilbage. Følg målingen fra sensor og firmware til netværk og Linux.",
            "Næsebladet er en teatralsk lyddesigner med et hak i øret, brede skuldre og meget lidt tålmodighed med upræcise målinger. Han går ned i tomme parkeringskældre for at optage ekkoer. Hans første album består af lyden af den samme teske, der rammer gulvet forskellige steder. I laboratoriet spørger han med samme myndighed: «Jeg hørte et svar. Hvordan ved du, hvad der svarede?»",
            ["IoT", "Sensorer og ekkolokalisering", "Firmware", "MQTT", "Embedded Linux", "Fejlfinding"],
            [new("Næsebladet", "/images/characters/bat/portrait.webp?v=5c15516e", "Rødbrun flagermus i blommefarvet fløjlsfrakke og brokadevest med en teske i vingekloen"),
             new("Lyddesigneren", "/images/characters/bat/lyddesigner.webp?v=5c15516e", "Næsebladet lytter efter ekkoer med sit optageudstyr"),
             new("Kalibrering", "/images/characters/bat/kalibrering.webp?v=5c15516e", "Næsebladet undersøger en sensor ved målebænken"),
             new("Dirigenten", "/images/characters/bat/dirigenten.webp?v=5c15516e", "Næsebladet dirigerer med sin teske og holder øje med forsøget"),
             new("Natoptagelse", "/images/characters/bat/natoptagelse.webp?v=5c15516e", "Næsebladet holder en tændt lommelygte, mens han gør klar til natoptagelsen")],
            [new("Den samme ske, tre forskellige rum", "Gentag forsøget med den samme ske og sammenlign optagelserne. Vægge, afstand og baggrundsstøj ændrer det, mikrofonen opfanger. Brug forskellene til at diskutere, hvilke dele af målingen du kan stole på."),
             new("Mål turen frem og tilbage", "En ultralydssensor sender en puls og måler tiden frem til ekkoet. Afstanden er lydens hastighed ganget med tiden og delt med to, fordi pulsen rejser begge veje. Hvis ekkoet udebliver, registrerer programmet et timeout, så manglende svar ikke bliver læst som nul centimeter."),
             new("Fra sensor til handling", "Vælg sensor og måleinterval, læs signalet med en mikrocontroller, og lad resten af programmet arbejde videre, mens du venter. Send værdien med enhed og tidspunkt via MQTT, eller reagér lokalt, hvis netværket forsvinder."),
             new("Find fejlen ét sted ad gangen", "Tjek forsyning, forbindelser og signal, før du følger målingen ind i firmwaren, hen til MQTT-brokeren og videre til Linux. Brug logs til at se, hvor værdien forsvinder, og test, hvordan enheden opfører sig, når en sensor eller forbindelsen fejler.")],
            [new("Se undervisningsbillederne", "/characters/bat#character-gallery-title", false, false),
             new("Se animationerne", "/characters/bat#character-animations-title", false, false),
             new("IoT og embedded på Målpinde", "https://maalpinde.lup.dk/sites/#iot", true, false),
             new("Arduino Oplà-guide", "/games/guide", false, false),
             new("Mød Cyberbien", "/characters/bee", false, false)])
        {
            Illustrations = BatTeachingMaterials.Illustrations,
            IllustrationsLabel = "infografikker",
            IllustrationsDescription = "Illustrationerne og øvelserne er knyttet til 24 målpinde i IoT og Embeddede systemer (17682) og otte i IoT og Embeddede Linux systemer (17683). Vælg et emne, og prøv øvelsen med dit hold.",
            AnimationSubject = "IoT og embedded",
            Animations = BatMotionMaterials.Animations,
            Reactions = ReactionsFor("bat"),
            LargeReactionPreviews = true,
            ReactionsDescription = "Næsebladet lytter, måler, finder støj og sender beskeder med MQTT. Hent emojierne som transparente PNG’er, eller brug dem i LUPs editor.",
            ScenesDescription = "Besøg parkeringskælderen, målebænken, drivhuset og scenen, hvor Næsebladet præsenterer sit teskealbum. Åbn billederne i fuld størrelse, eller hent dem som PNG.",
            Scenes = [..BatMotionMaterials.Scenes, ..OutfitScenes("bat",
                "Næsebladet i brokadevest og butterfly står på et dirigentpodie i et tomt teater og løfter en teske som taktstok.",
                "Næsebladet i grøn hawaiiskjorte med orange blomster holder øje med en optager, en teske og et glas lemonade på en terrasse ved havet.")]
        },
        new("gitmejsen", "Gitmejsen", "Underviser i Git og versionsstyring", "Git · Historik og samarbejde", false,
            "Følg Gitmejsen gennem dit første commit, se hvor branches deler sig, og flet to kollegers arbejde.",
            "Gitmejsen er en topmejse med koboltblåt tørklæde og værksted i en finsk granlund. Hun gemmer frø i barkens sprækker og mærker sine forsøg med små skilte. Når et projekt knækker, finder hun den sidste version, der virkede, og læser ændringen sammen med eleven. »Hvad ændrede vi, og hvad skal den næste kunne forstå?«",
            ["Git", "Versionsstyring", "Topmejse", "Commit", "Branches", "Mergekonflikter", "Stash"],
            GitmejsenMaterials.Appearances,
            [new("Find en tidligere ændring", "Brug git log --oneline -- README.md til at se de commits, der ændrede filen. Vælg et commit-id og brug git show efterfulgt af id’et for at læse, hvad der ændrede sig."),
             new("Gem en kladde under barken", "Med git stash lægger hun lokale, ufærdige ændringer til side, mens hun hjælper med noget andet. Når hun er tilbage, læser hun sin liste med git stash list og henter kladden frem igen med git stash apply."),
             new("Git er bygget i fællesskab", "Linus Torvalds lavede det første Git-commit i 2005 til arbejdet med Linux. Junio C Hamano tog over som vedligeholder. Siden har mange bidraget. Derrick Stolee lagde grunden til kommandoen git sparse-checkout, og Julia Evans og Marie Claire LeBlanc Flanagan skrev en ny begyndervejledning.")],
            [new("Prøv øvelserne", "/characters/gitmejsen#character-gallery-title", false, false),
             new("Linus’ første Git-commit", "https://github.com/git/git/commit/e83c5163316f89bfbde7d9ab23ca2e25604af290", true, false),
             new("Junio om at overtage Git", "https://github.blog/open-source/git/celebrating-15-years-of-git-an-interview-with-git-maintainer-junio-hamano/", true, false),
             new("Derricks sparse-checkout-bidrag", "https://github.com/git/git/commit/94c0956b60969bbbb3ead19638d52591a59d713c", true, false),
             new("Julia og Marie Claires vejledning", "https://github.com/git/git/commit/8f0635da918be894dab8381735c0a50ef4ce66bb", true, false)])
        {
            Portrait = new("Gitmejsen", "/images/characters/gitmejsen/portrait-transparent.webp", "Gitmejsen med sort-hvid fjertop og koboltblåt tørklæde"),
            Illustrations = GitmejsenMaterials.Illustrations,
            IllustrationsLabel = "øvelser",
            IllustrationsDescription = "Prøv elleve Git-øvelser i lokale øvemapper. Begynd med dit første commit, og brug tegninger, kladder og syltetøj fra Mumi-universet til at øve historik, samarbejde og fejlfinding.",
            AnimationSubject = "Git og versionsstyring",
            Animations = GitmejsenMaterials.Animations,
            Reactions = ReactionsFor("gitmejsen"),
            LargeReactionPreviews = true,
            ReactionsDescription = "Brug Gitmejsens reaktioner i en notesbog, eller hent dem som transparente PNG’er.",
            Scenes = [..GitmejsenMaterials.Scenes, ..OutfitScenes("gitmejsen",
                "Gitmejsen i grøn fløjlskappe og blåt tørklæde ved hvide blomster og en messinglampe i et træhus ved søen.",
                "Gitmejsen med blåt tørklæde og en koralfarvet blomsterkrans ved en picnic med kurv og ananas ved søen.")],
            ScenesDescription = "Kig ind i Gitmejsens værksted, og tag med til Mumihuset, Snusmumrikkens lejr og fyret på øen. Der gemmer sig også fire små hilsner fra Mumi-universet."
        },
        new("karla", "Karla Eremitkrebs", "Underviser i mobiludvikling med Flutter", "Flutter · Dart · Mobiludvikling", false,
            "Byg en app med Karla, og se hvordan det samme indhold får plads på mobil og tablet.",
            "Karla udvikler apps i sit værksted ved kysten. Hun står ved bordet i blommefarvet vest med mobilen i den ene klo og sin bølgede turkise skal på ryggen. Eleverne følger hendes opskriftsapp fra de første widgets til en afprøvet version til Android og iOS. Hendes faste spørgsmål er »Hvad får vi plads til her?«",
            ["Flutter", "Dart", "Mobiludvikling", "Android", "iOS", "Widgets", "Responsivt layout", "Tilgængelighed"],
            [new("Karla", "/images/characters/karla/portrait.webp", "Karla står med en mobil og bærer en bølget turkis spiralskal og en blommefarvet vest."),
             new("Ved arbejdsbordet", "/images/characters/karla/workshop.webp", "Karla tester den samme opskriftsapp på en mobil og en tablet ved sit træbord.")],
            [new("Giv indholdet plads", "På en smal telefon viser opskriftsappen én skærm ad gangen. På en bred skærm kan listen og den valgte opskrift stå side om side. Karla bruger LayoutBuilder til at se, hvor meget plads layoutet faktisk får."),
             new("Mærk et tryk helt ind i koden", "Tryk på en opskrift, markér den som favorit, og se hvilken tilstand der ændrer sig. Afprøv også at gå tilbage og gøre teksten større på begge enheder."),
             new("Prøv de svære situationer", "Karla tester, hvad der sker ved langsomt net, tomme svar og fejl. Hun bruger en widgettest til at gentage det samme klik, og kører hele opgaven på fysiske enheder før udgivelse.")],
            [new("Prøv Karlas Flutter-øvelser", "/characters/karla#character-gallery-title", false, false),
             new("Lær Flutter", "https://docs.flutter.dev/learn", true, false),
             new("Se adaptivt layout i Flutter", "https://docs.flutter.dev/ui/adaptive-responsive", true, false)])
        {
            Illustrations = KarlaMaterials.Illustrations,
            IllustrationsLabel = "Flutter-illustrationer",
            IllustrationsDescription = "Byg videre på den samme opskriftsapp gennem 12 billeder med små øvelser. Arbejd med widgets, layout, tilstand, API, tilgængelighed og udgivelse.",
            Reactions = ReactionsFor("karla"),
            LargeReactionPreviews = true,
            ReactionsDescription = "Brug Karlas reaktioner og Flutter-emojis i notesbøgerne, eller hent dem som transparente PNG’er.",
            Scenes = OutfitScenes("karla",
                "Karla demonstrerer opskriftsappen på mobil og tablet i sit aftenværksted til Fancy Friday.",
                "Karla i hawaiiskjorte afprøver mobil og tablet ved et arbejdsbord udendørs ved kysten."),
            ScenesDescription = "Karla viser sin app frem til Fancy Friday og tager prototypen med ud i kystlyset til Hawaii-onsdag."
        },
        new("iben", "Iben Ildflue", "Underviser i Blazor med C# og .NET", "Blazor · ASP.NET Core", false,
            "Tænd en lerlanterne med Iben Sanderson Edwards Fowler, og følg et klik fra browseren til C# og tilbage til skærmen.",
            "LUP.dk er bygget med Blazor WebAssembly, så du bruger allerede Blazor på denne side. I sit aftenlab spørger Iben Sanderson Edwards Fowler holdet »Hvilken værdi skal ændre sig, når jeg trykker her?« Prøv hendes lysdæmper. Når du trækker i skyderen, kører komponentens C#-kode i din browser og opdaterer lanternen og procenttallet.",
            ["Blazor", "C#", ".NET", "Razor", "Databinding", "EventCallback", "Komponenter"],
            [new("Iben", "/images/characters/iben/iben-fritlagt.webp", "Iben Ildflue svæver med mørke krøller, indigoblå vinger og en ravlysende bagkrop."),
             new("Portræt i labbet", "/images/characters/iben/portrait.webp", "Iben Ildflue med mørk krøllet hestehale, indigoblå vinger og lilla overskjorte med Blazor-mærke."),
             new("I aftenlabbet", "/images/characters/iben/workshop.webp", "Iben flyver med et ravfarvet lysspor hen til en skærm med tre lanternekomponenter.")],
            [new("Ét kort, tre lanterner", "Iben bruger den samme Razor-komponent tre gange. Hvert kort får sit eget navn som parameter. En ændring i komponentens udseende slår igennem på alle tre kort."),
             new("Hvem ejer værdien?", "Hvis en anden komponent skal huske, hvilken lanterne der er tændt, kan kortet sende valget til sin forælder med EventCallback. Forælderen gemmer valget og giver kortet den nye værdi tilbage."),
             new("Historien om Ibens navn", "Sanderson, Edwards og Fowler er en hilsen til Steve Sanderson, Damian Edwards og David Fowler fra Blazor- og ASP.NET-miljøet.")],
            [new("Prøv Ibens lysdæmper", "/characters/iben#iben-binding", false, false),
             new("Se Blazor-øvelserne", "/characters/iben#character-gallery-title", false, false),
             new("Blazor på Microsoft Learn", "https://learn.microsoft.com/aspnet/core/blazor/", true, false)])
        {
            Illustrations = IbenMaterials.Illustrations,
            IllustrationsLabel = "Blazor-illustrationer",
            IllustrationsDescription = "Undersøg binding, hændelser og komponenter gennem 12 illustrationer med Razor-kode og forsøg, du selv kan afprøve.",
            Reactions = ReactionsFor("iben"),
            LargeReactionPreviews = true,
            ReactionsDescription = "Find Ibens reaktioner og Blazor-emojis til notesbogen, eller hent en transparent PNG.",
            Scenes = OutfitScenes("iben",
                "Iben viser tre lanternekort på en stor skærm til Fancy Friday, iført en blommefarvet jakke.",
                "Iben i blomstret skjorte vipper skærmen på sin bærbare i et åbent værksted ved havet."),
            ScenesDescription = "Tag med Iben ud af aftenlabbet til Fancy Friday og Hawaii-onsdag."
        },
        new("beaver", "Bæver", "Underviser i Sikkerhed og test · Blå team", "Sikkerhed og test", false,
            "Den rolige systembygger på blåt team: sikker kode, adgangskontrol, logs og tests, der holder løsningen robust.",
            "Bæver underviser i Sikkerhed og test fra det blå teams perspektiv. Med tablet og logbog undersøger Bæver, hvordan vi beskytter systemet, opdager fejl og gør rettelser holdbare. Arbejdet er roligt, grundigt og praktisk: forstå problemet, styrk løsningen, og skriv en test, der passer på den fremover.",
            ["Blå team", "Sikker kode", "Regressionstests"],
            [new("Portræt", "/images/characters/beaver/portrait.png", "Bæver, en venlig brun bæver med tydelig flad hale, blå underviserjakke og en tablet med logs")],
            [new("Hvorfor en bæver?", "Bæverens byggeri og vedligeholdelse er en god metafor for robuste systemer. Det handler om at bygge med omtanke, holde øje med svage steder og forstærke løsningen, når forholdene ændrer sig."),
             new("Sikkerhed, der kan efterprøves", "Bæver arbejder med sikre standardindstillinger, adgangskontrol, logging og automatiserede regressionstests. Når Ræv finder en svaghed, undersøger de sammen årsagen og kontrollerer, at rettelsen virker.")],
            [new("Mød Ræv på rødt team", "/characters/fox", false, false),
             new("Se Cyberbiens undervisning", "/characters/bee", false, false)])
        {
            Portrait = new("Portræt", "/images/about/beaver.webp", "Bæver, en venlig brun bæver med tydelig flad hale, blå underviserjakke og en tablet med logs"),
            Reactions = ReactionsFor("beaver"),
            LargeReactionPreviews = true,
            ReactionsDescription = "Bævers reaktioner fra det blå team: rolige forklaringer, opmuntring, adgangskontrol, logs og tests. Åbn en original i fuld størrelse, eller hent en transparent PNG.",
            Scenes = OutfitScenes("beaver",
                "Bæver retter sin gyldne butterfly ved et klaver. Han har blå fløjlssmoking og briller, og den brede, flade hale ligger på gulvet.",
                "Bæver har en blå blomsterskjorte på og holder fast i en flettet parasol på en træbro ved havet. Hans flade hale hviler på broen.")
        },
        new("fox", "Ræv", "Underviser i Sikkerhed og test · Rød team", "Sikkerhed og test", false,
            "Den nysgerrige sikkerhedstester på rødt team: undersøger angrebsflader, uventede input og systemets rettigheder.",
            "Ræv underviser i Sikkerhed og test fra det røde teams perspektiv. Med notesbog og testskitser udfordrer Ræv de antagelser, et system bygger på: Hvad hvis inputtet er anderledes, eller brugeren prøver en anden vej? Testen foregår inden for aftalte rammer, og fundene dokumenteres, så de kan forstås, rettes og testes igen.",
            ["Rød team", "Etisk sikkerhedstest", "Angrebsflader"],
            [new("Portræt", "/images/characters/fox/portrait.png", "Ræv, en venlig rødbrun ræv med busket hale, røde tøjdetaljer og en notesbog med testskitser")],
            [new("Hvorfor en ræv?", "Ræven repræsenterer opfindsomhed og evnen til at undersøge alternative veje. Det er en god metafor for etisk sikkerhedstest: at udfordre antagelser og finde grænsetilfælde, som den første løsning måske har overset."),
             new("Find svagheden, og del forståelsen", "Ræv arbejder med angrebsflader, uventede input og afprøvning af rettigheder. Ræv og Bæver er kolleger: De deler fund, styrker løsningen og skriver tests, der viser, om forbedringen holder.")],
            [new("Mød Bæver på blåt team", "/characters/beaver", false, false),
             new("Se Cyberbiens undervisning", "/characters/bee", false, false)])
        {
            Portrait = new("Portræt", "/images/about/fox.webp", "Ræv, en venlig rødbrun ræv med busket hale, røde tøjdetaljer og en notesbog med testskitser"),
            Reactions = ReactionsFor("fox"),
            LargeReactionPreviews = true,
            ReactionsDescription = "Rævs reaktioner fra det røde team: nysgerrige spørgsmål, nye idéer, undersøgende tests og fund, der deles med kollegerne. Åbn en original i fuld størrelse, eller hent en transparent PNG.",
            Scenes = OutfitScenes("fox",
                "Ræv står i en teaterfoyer i bordeaux fløjlsjakke og sort butterfly med notesbogen åben og den buskede hale synlig.",
                "Ræv står i rød blomsterskjorte på en træbro ved et vandfald og holder notesbogen åben ved rækværket.")
        }
    ];

    public static CharacterProfile? Find(string? slug) =>
        All.FirstOrDefault(character => string.Equals(character.Slug, slug, StringComparison.OrdinalIgnoreCase));

    private static CharacterIllustration UptimeScene(string file, string title, string alt) =>
        OutfitScene("uptimedaddy", file, title, alt);

    private static CharacterIllustration[] OutfitScenes(string slug, string fancyFridayAlt, string hawaiiAlt) =>
    [
        OutfitScene(slug, "fancy-friday", "Fancy Friday", fancyFridayAlt),
        OutfitScene(slug, "hawaii-onsdag", "Hawaii-onsdag", hawaiiAlt)
    ];

    private static CharacterIllustration OutfitScene(string slug, string file, string title, string alt)
    {
        var path = $"/images/characters/{slug}/scenes/{file}";
        return new(title, path + ".png", alt, 1536, 1024) { Preview = path + ".webp" };
    }

    private static CharacterIllustration RuneRun(string file, string title, string alt, int width = 1536, int height = 1024) =>
        new(title, $"/images/characters/lupp/rune-run/{file}.png", alt, width, height)
        {
            Preview = $"/images/characters/lupp/rune-run/{file}.webp"
        };

    private static CharacterIllustration[] ReactionsFor(string slug) => CharacterEmojiCatalog.All
        .Where(asset => asset.CharacterSlug == slug)
        .Select(asset => new CharacterIllustration(asset.Title, asset.Image, asset.Alt, asset.Width, asset.Height)
        {
            Preview = asset.Preview
        }).ToArray();

    private static CharacterIllustration[] InfographicsFor(string slug) => CharacterInfographicCatalog.All.Concat(ChameleonInfographicCatalog.All)
        .Concat(UptimeDaddyInfographicCatalog.All)
        .Concat(KnudInfographicCatalog.All)
        .Where(asset => asset.CharacterSlug == slug)
        .Select(asset => new CharacterIllustration(asset.Title, asset.Image, asset.Alt, asset.Width, asset.Height)
        {
            Preview = asset.Preview,
            Stage = asset.Stage,
            Objectives = asset.Objectives,
            Summary = asset.Summary,
            Explanation = asset.Explanation,
            Code = asset.Sql,
            Sources = asset.Sources.Select(source => new CharacterLink(source.Label, source.Href, true, false)).ToArray()
        }).ToArray();
}

public sealed record CharacterProfile(string Slug, string Name, string Role, string Home, bool ComingSoon,
    string Summary, string Description, IReadOnlyList<string> Tags, IReadOnlyList<CharacterAppearance> Appearances,
    IReadOnlyList<CharacterFeature> Features, IReadOnlyList<CharacterLink> Links)
{
    public string Path => "/characters/" + Slug;
    public CharacterAppearance? Portrait { get; init; }
    public CharacterAppearance? DisplayPortrait => Portrait ?? Appearances.FirstOrDefault();
    public IReadOnlyList<CharacterIllustration> Illustrations { get; init; } = [];
    public string IllustrationsLabel { get; init; } = "illustrationer";
    public string IllustrationsDescription { get; init; } = "Åbn en illustration i fuld størrelse, eller hent originalen som PNG.";
    public IReadOnlyList<CharacterIllustration> Reactions { get; init; } = [];
    public bool LargeReactionPreviews { get; init; }
    public string? ReactionsDescription { get; init; }
    public IReadOnlyList<CharacterIllustration> Scenes { get; init; } = [];
    public string ScenesDescription { get; init; } = "Små fortællinger med karakteren. Åbn et billede i fuld størrelse, eller hent en PNG.";
    public IReadOnlyList<CharacterAnimation> Animations { get; init; } = [];
    public IReadOnlyList<CharacterCollaboration> Collaborations { get; } = CharacterCollaborations.For(Slug);
    public CharacterHome? Residence => CharacterHomes.For(Slug);
    public CharacterPosters? Posters { get; } = CharacterPosters.For(Slug);
    public string AnimationSubject { get; init; } = "databaser";
    public IEnumerable<CharacterMaterialGroup> Materials
    {
        get
        {
            if (Reactions.FirstOrDefault() is { } reaction)
                yield return new("emojis", Reactions.Count, "character-reactions-title", reaction.Preview, reaction.Alt);
            if (Scenes.FirstOrDefault() is { } scene)
                yield return new("miljøer", Scenes.Count, "character-scenes-title", scene.Preview, scene.Alt);
            if (Collaborations.FirstOrDefault() is { } collaboration)
                yield return new(Collaborations.Count == 1 ? "fælles billede" : "fælles billeder",
                    Collaborations.Count, CharacterCollaboration.SectionId, collaboration.Preview, collaboration.Alt);
            if (Illustrations.FirstOrDefault() is { } illustration)
                yield return new(IllustrationsLabel, Illustrations.Count, "character-gallery-title", illustration.Preview, illustration.Alt);
            if (Animations.FirstOrDefault() is { } animation)
                yield return new("GIF-animationer", Animations.Count, "character-animations-title", animation.Poster, animation.Alt);
            if (Residence is { } home)
                yield return new("billeder af hjemmet", home.Views.Count, CharacterHome.SectionId, home.Views[0].Preview, home.Views[0].Alt);
            if (Posters is { } posters)
                yield return new("plakater", posters.Items.Count, CharacterPosters.SectionId, posters.Thumbnail, posters.Items[0].Alt);
        }
    }
}

public sealed record CharacterMaterialGroup(string Label, int Count, string SectionId, string Preview, string Alt);
public sealed record CharacterAppearance(string Name, string Image, string Alt)
{
    public string? Persona { get; init; }
    public string? Story { get; init; }
}
public sealed record CharacterFeature(string Title, string Description)
{
    public CharacterLink? Source { get; init; }
}
public sealed record CharacterLink(string Label, string Href, bool External, bool RequiresLogin);
public sealed record CharacterIllustration(string Title, string Image, string Alt, int Width, int Height)
{
    public string Preview { get; init; } = Image;
    public string? Stage { get; init; }
    public IReadOnlyList<int> Objectives { get; init; } = [];
    public string? Summary { get; init; }
    public IReadOnlyList<string> Explanation { get; init; } = [];
    public string? Code { get; init; }
    public IReadOnlyList<CharacterLink> Sources { get; init; } = [];
}
public sealed record CharacterAnimation(string Id, string Title, string Topic, string Description, string Image, string Poster, string Alt, int Width, int Height);
