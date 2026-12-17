using Mercantec.Tech.Web.Characters;
using Mercantec.Tech.Web.Courses;

namespace Mercantec.Tech.Web.Public;

/// <summary>The electives are a detour on the way to the final exam.</summary>
public sealed record FlightStop(string Slug, string Name, string GuideSlug, string Story, string Alt)
{
    public CourseTemplate Plan { get; } = CourseTemplateCatalog.Find(Slug)
        ?? throw new ArgumentException($"Ukendt undervisningsplan: {Slug}");

    public CharacterProfile Guide { get; } = CharacterCatalog.Find(GuideSlug)
        ?? throw new ArgumentException($"Ukendt karakter: {GuideSlug}");
    public string Label => Plan.Kind == CourseKind.Valgfag ? "Valgfag" : Plan.Title.Split(" (")[0];
    public string Image => Artwork(Slug);
    public static string Artwork(string name) => $"images/flyveruten/{name}.webp?v=2";

    public static IReadOnlyList<FlightStop> All { get; } =
    [
        new("h1", "Markedspladsen", "iben",
            "har sat æbler til salg. Hvad sker der, når du lægger ét i kurven? Giv varen en pris i C#, gem den i SQL, og vis den i Blazor.",
            "En æblebod med lilla markise og glødende lamper i en flettet kurv."),
        new("h2", "Hotellet", "bilbo",
            "har to gæster og ét ledigt værelse. Byg et bookingsystem med et API, der forhindrer dobbeltbookinger og sender en bekræftelse på mail.",
            "Et bindingsværkshotel med tårnur og brombær på en stor rejsekuffert."),
        new("h3", "Vejrstationen", "bat",
            "vil måle temperaturen på øen. Få en Arduino til at sende målingerne til et API, og følg vejret på dit eget dashboard.",
            "Et gotisk tårn med flagermusvinger, rødt termometer og vindmåler i messing."),
        new("h4", "Mobilappen", "karla",
            "mister forbindelsen på kundebesøg. Byg en app i Flutter, der gemmer ændringer på telefonen og synkroniserer dem, når nettet er tilbage.",
            "En mobil med et kontaktkort på et koralrev formet som et turkis sneglehus."),
        new("h5", "Containerhavnen", "knud",
            "vil prøve din kode på sin server. Til minisvendeprøven samler du sensordata, pakker din løsning i Docker og sætter den i drift på Linux.",
            "En gul kran løfter en rød container over dækket på et tegneserieskib."),
        new("deploy-or-die", "Deploy or Die", "whale",
            "er klar til nedtælling. Din app virker på din computer. Byg en pipeline, der tester dine ændringer og sender en ny version på nettet.",
            "En rød og hvid raket på en affyringsrampe med mørkeblå strik og et gyldent anker."),
        new("game-design", "Game Design", "lupp",
            "kan ikke nå den sidste mønt. Er springet for svært? Byg Rune Run sammen, lav dit eget spil, og justér banen, når du har set andre spille den.",
            "En lilla controller af modellervoks med en lyserød borg og svævende mønter."),
        new("machine-learning", "Machine Learning", "chameleon",
            "vil sortere æbler og pærer. Træn en model i Python, og prøv den på frugter, den aldrig har set før. Hvor tager den fejl?",
            "En frugtsorteringsmaskine med glasrør og tandhjul på en sammenrullet kamæleonhale."),
        new("h6", "Svendeprøven", "gummianden",
            "lytter, mens du øver din fremlæggelse. Forklar dit svendeprojekt højt.",
            "En pokal med studenterhue og et svendebrev i et badekar med sæbebobler.")
    ];
}
