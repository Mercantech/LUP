namespace Mercantec.Tech.Contracts.City;

public sealed record CityDistrict(string Name, int Cost, int RequiredProduction, int UpgradeFactor, int FirstOrder);
public sealed record CityDefinition(int Id, string Name, string Character, string Avatar,
    string Item, string Verb, string Ability, int Seconds, int HireCost, int UnitValue);

public static class CityCatalog
{
    // Stable identifiers in saved cities. Each trio is a source, a workshop and a shop.
    public const int Count = 12;
    public const int Columns = 12;
    public const int Rows = 8;
    public const int Width = 3;
    public const int Height = 2;
    public const int MaxLevel = 50;
    public const int MilestonesPerDistrict = 7;

    public static readonly IReadOnlyList<CityDistrict> Districts = Array.AsReadOnly<CityDistrict>(
    [
        new("Frugtkvarteret", 0, 0, 9, 1_000),
        new("Værkstedskvarteret", 1_500_000, 3_400_000, 58, 2_000),
        new("Teknologikvarteret", 6_000_000, 2_100_000, 235, 4_000),
        new("Havnekvarteret", 16_000_000, 2_200_000, 1_270, 10_000)
    ]);

    // Each order depends on local output. Even with max speed and continuous bonuses
    // the four sequential workshops need over ten weeks to fill them.
    public static int ProductionGoal(int district) =>
        district + 1 < Districts.Count ? Districts[district + 1].RequiredProduction : 6_900_000;

    public static readonly IReadOnlyList<CityDefinition> Buildings = Array.AsReadOnly<CityDefinition>(
    [
        new(0, "Bærplantage", "BIP-01", "bip01", "brombær", "Høst bær",
            "Høster 4 bær i stedet for 3.", 8, 48, 2),
        new(1, "Syltetøjskøkken", "Bilbo Backend", "bilbo", "glas syltetøj", "Kog syltetøj",
            "Koger 2 glas af 3 bær i stedet for 1 glas af 2 bær.", 7, 24, 12),
        new(2, "Syltetøjsbod", "Raymond", "raymond", "solgte glas", "Sælg syltetøj",
            "Sælger op til 2 glas ad gangen.", 7, 96, 12),

        new(3, "Savværk", "Bæver", "beaver", "brædder", "Sav træ",
            "Skærer 5 brædder i stedet for 3.", 14, 1_200, 8),
        new(4, "Brikværksted", "Knud Kernal", "knud", "sæt brikker", "Lav brikker",
            "Fremstiller brikker 25 % hurtigere.", 14, 1_800, 54),
        new(5, "Spilbutik", "LUPP", "lupp", "solgte brætspil", "Sælg spil",
            "Hæver salgsprisen på et brætspil fra 60 til 75 bymønter.", 10, 2_400, 60),

        new(6, "Laboratorium", "Næsebladet", "bat", "komponenter", "Lav dele",
            "Producerer 6 komponenter i stedet for 4.", 21, 14_000, 40),
        new(7, "Elektronikfabrik", "Karla Eremitkrebs", "karla", "elektronikenheder", "Saml elektronik",
            "Bruger 2 komponenter pr. enhed i stedet for 3.", 16, 22_000, 240),
        new(8, "Elektronikbutik", "UptimeDaddy", "uptimedaddy", "solgte enheder", "Sælg elektronik",
            "Fordobler lagerpladsen til elektronik.", 15, 30_000, 280),

        new(9, "Pakkeri", "Gitmejsen", "gitmejsen", "kasser", "Pak kasser",
            "Pakker 8 kasser i stedet for 5.", 32, 90_000, 180),
        new(10, "Fragtterminal", "Cyberbien", "bee", "forseglede kasser", "Kontrollér last",
            "Kontrollerer 3 kasser ad gangen i stedet for 1.", 21, 120_000, 480),
        new(11, "Eksporthavn", "Docker", "whale", "afsendte kasser", "Eksportér",
            "Sender op til 4 kasser af sted pr. skib.", 28, 180_000, 540)
    ]);
}
