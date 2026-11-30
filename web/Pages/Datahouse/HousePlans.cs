namespace Mercantec.Tech.Web.Pages.Datahouse;

internal static class HousePlans
{
    // Geometry simplified from drawings K01_H1_N012 A and K01_H1_N013 A.
    internal const int Width = 990;
    internal const int Height = 572;

    internal static readonly Floor Ground = new(
        "stue", "Stueplan", "K01_H1_N012", "14.11.2016",
        "M28 28 H960 V276 H950 V313 H960 V544 H28 V313 H40 V282 H28 Z",
        "M54 36h42m26 0h52m23 0h49m35 0h41m23 0h54m23 0h54m22 0h47m31 0h50m23 0h52m26 0h43m24 0h50m28 0h21 " +
        "M55 536h46m35 0h38m24 0h51m38 0h35m22 0h54m22 0h48m29 0h50m27 0h43m43 0h41m34 0h38m34 0h52m30 0h41",
        [
            Box("01.01", "Forrum", "adgang", 42, 250, 184, 75, labelY: 303),
            new("01.02", "Formidling", "undervisning", "M42 325 H226 V395 H341 V531 H42 Z", 145, 438, 86) { LocalName = "Alan Turing", LocalNumber = "A33" },
            Box("01.03", "AV-rum", "undervisning", 341, 395, 74, 136, 17) with
                { LocalName = "Peter Naur", LocalNumber = "A29", CurrentUse = "Mødelokale" },
            Box("01.04", "Forrum", "adgang", 474, 393, 38, 54, mapName: ""),
            Box("01.05", "Handicaptoilet", "service", 415, 393, 59, 54, mapName: "HC-WC"),
            new("01.06", "Urinalområde", "service", "M415 447 H515 V531 H415 Z", 465, 477, MapName: "Urinaler"),
            Box("01.07", "Toilet", "service", 515, 503, 53, 28, mapName: ""),
            Box("01.08", "Toilet", "service", 515, 475, 53, 28, mapName: ""),
            Box("01.09", "Toilet", "service", 515, 447, 53, 28, mapName: ""),
            Box("01.10", "Rengøring", "service", 512, 417, 56, 30, mapName: ""),
            Box("01.11", "Kontor", "service", 720, 395, 91, 136, 19),
            Box("01.12", "Kontor", "service", 811, 395, 132, 136, 28) with { LocalName = "Charles Babbage", LocalNumber = "A23" },
            Box("01.13", "Kopi", "service", 846, 318, 49, 77, 5),
            Box("01.14", "Teknik", "service", 895, 318, 48, 77, 6),
            new("01.15", "Forrum med trappe og elevator", "adgang", "M792 205 H943 V318 H846 V390 H792 Z", 819, 299, MapName: "Forrum"),
            Box("01.16", "Depot", "service", 795, 121, 148, 84, 19),
            Box("01.17", "Serverrum", "service", 795, 41, 148, 80, 19),
            Box("01.18", "Open Learning Center", "undervisning", 267, 41, 528, 209, 176, labelX: 531),
            new("01.20", "Projektområde", "projekt", "M267 250 H792 V390 H720 V531 H568 V393 H226 V325 H226 V250 H267 Z", 500, 302, 120),
            Box("01.21", "Formidling", "undervisning", 42, 41, 225, 209, 73) with { LocalName = "Steve Jobs", LocalNumber = "A30" }
        ]);

    internal static readonly Floor First = new(
        "1", "1. sal", "K01_H1_N013", "14.11.2016",
        "M28 28 H960 V544 H28 Z",
        "M54 36h42m24 0h52m26 0h53m23 0h51m24 0h51m24 0h45m34 0h49m28 0h45m25 0h50m28 0h45m26 0h52m28 0h50 " +
        "M54 536h47m25 0h48m24 0h48m26 0h52m26 0h47m28 0h44m35 0h43m31 0h48m27 0h49m27 0h47m28 0h48m27 0h50 M951 95v43m0 111v42",
        [
            new("02.01", "Repos", "adgang", "M226 248 H263 V354 H228 V426 H211 V323 H226 Z", 244, 309, MapName: ""),
            new("02.02", "Formidling", "undervisning", "M42 324 H211 V426 H223 V531 H42 Z", 123, 434, 60)
                { LocalName = "Linus Torvalds", LocalNumber = "1.41" },
            Box("02.03", "Flexrum", "undervisning", 223, 426, 193, 105, 33) with { LocalName = "Margaret Hamilton" },
            Box("02.04", "Forrum", "adgang", 472, 426, 43, 52, mapName: ""),
            Box("02.05", "Handicaptoilet", "service", 416, 426, 56, 52, mapName: "HC-WC"),
            Box("02.06", "Toilet", "service", 416, 478, 58, 25, mapName: ""),
            Box("02.07", "Toilet", "service", 416, 503, 58, 28, mapName: ""),
            Box("02.08", "Forrum", "adgang", 474, 478, 41, 53, mapName: ""),
            Box("02.09", "Toilet", "service", 515, 503, 58, 28, mapName: ""),
            Box("02.10", "Lærertoilet", "service", 515, 478, 78, 25, mapName: ""),
            Box("02.11", "Lærergarderobe", "service", 515, 426, 79, 52, mapName: "Garderobe"),
            new("02.12", "Lærerfaciliteter", "service", "M594 426 H943 V531 H573 V503 H593 V478 H594 Z", 768, 479, 61),
            Box("02.13", "Depot", "service", 850, 318, 93, 108, 16, labelY: 391),
            new("02.14", "Forrum med trappe og elevator", "adgang", "M796 205 H943 V318 H850 V426 H789 V354 H796 Z", 822, 290, MapName: "Forrum"),
            Box("02.15", "Projektområde", "projekt", 797, 41, 146, 164, 38) with
                { LocalName = "Bjarne Stroustrup", LocalNumber = "A1.38" },
            Box("02.17", "Elektriker", "undervisning", 493, 41, 304, 207, 100) with
                { LocalName = "Larry Page", LocalNumber = "A1.40", CurrentUse = "Programmerings OLC" },
            Box("02.18", "Automatik", "undervisning", 42, 41, 451, 207, 150) with
                { LocalName = "Sergej Brin", LocalNumber = "A1.42", CurrentUse = "OLC" },
            new("02.19", "Projektområde", "projekt", "M263 354 H789 V426 H228 V354 Z", 506, 389, 60)
        ]);

    internal static readonly IReadOnlyList<Floor> Floors = [Ground, First];

    internal static readonly (string Kind, string Label)[] Categories =
    [
        ("undervisning", "Undervisning"),
        ("projekt", "Projektområder"),
        ("adgang", "Gang og adgang"),
        ("service", "Øvrige rum")
    ];

    private static Room Box(string id, string name, string kind, int x, int y, int width, int height,
        int? area = null, string? mapName = null, int? labelX = null, int? labelY = null) =>
        new(id, name, kind, $"M{x} {y}h{width}v{height}h-{width}Z",
            labelX ?? x + width / 2, labelY ?? y + height / 2, area, mapName);

    internal sealed record Floor(string Key, string Name, string Document, string RevisionDate,
        string Outline, string Windows, IReadOnlyList<Room> Rooms);

    internal sealed record Room(string Id, string Name, string Kind, string Shape, int X, int Y,
        int? Area = null, string? MapName = null)
    {
        internal string? LocalName { get; init; }
        internal string? LocalNumber { get; init; }
        internal string? CurrentUse { get; init; }
        internal string Title => LocalName ?? Name;
        internal string Number => LocalNumber ?? Id;
        internal string Label => MapName ?? Title;
    }
}
