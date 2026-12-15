using System.Globalization;
using System.Text;

namespace Mercantec.Tech.Contracts;

/// <summary>Friendly names shared by the preview, hold guide and server. No pupil data is needed.</summary>
public static class ProjectNames
{
    private static readonly string[] Adjectives =
    [
        "Raske", "Flyvende", "Modige", "Snedige", "Nysgerrige", "Hoppende", "Dansende", "Kloge",
        "Kvikke", "Lynhurtige", "Muntre", "Smilende", "Flittige", "Eventyrlystne", "Seje", "Stærke",
        "Flinke", "Ivrige", "Fløjlsbløde", "Gyldne", "Glade", "Vilde", "Skarpe", "Kreative",
        "Opmærksomme", "Smarte", "Opfindsomme", "Svævende", "Frygtløse", "Gavmilde", "Listige", "Tålmodige"
    ];

    private static readonly string[] Animals =
    [
        "oddere", "ræve", "ugler", "falke", "pingviner", "bævere", "delfiner", "pandaer",
        "kænguruer", "egern", "løver", "kaniner", "grævlinger", "ravne", "papegøjer", "aber",
        "isbjørne", "sæler", "geparder", "tigre", "vaskebjørne", "koalaer", "alpakaer", "hjorte",
        "pindsvin", "søheste", "pumaer", "bjørne", "ørne", "giraffer", "lemurer", "blæksprutter"
    ];

    // A fresh request ID shuffles the two sets of 32 words. Odd steps visit every position
    // once before repeating. Rotate the pairings each round, giving 1,024 distinct names.
    public static string Group(Guid seed, int ordinal = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        Span<byte> bytes = stackalloc byte[16];
        seed.TryWriteBytes(bytes);
        var first = bytes[0] ^ bytes[5] ^ bytes[10] ^ bytes[15];
        var last = bytes[1] ^ bytes[4] ^ bytes[11] ^ bytes[14];
        var position = ordinal % 32;
        var round = ordinal / 32;
        var adjective = Adjectives[(first + position * (bytes[2] | 1)) % 32];
        var animal = Animals[(last + position * (bytes[3] | 1) + round) % 32];
        return ordinal < 1024 ? $"{adjective} {animal}" : $"{adjective} {animal} {1 + ordinal / 1024}";
    }

    public static string Suggest(Guid seed, IEnumerable<string> taken)
    {
        var reserved = taken.Select(name => name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var ordinal = 0; ; ordinal++)
        {
            var name = Group(seed, ordinal);
            if (!reserved.Contains(name)) return name;
        }
    }

    // Leave room for the hyphen and eight project digits in GitHub's 100-character limit.
    public static string RepositoryPrefix(string subject, string group)
    {
        const int budget = 100 - 9 - 1;
        var course = Slug(subject, "projekt");
        var team = Slug(group, "gruppe");
        var courseLength = Math.Min(course.Length, Math.Max(budget / 2, budget - team.Length));
        var teamLength = Math.Min(team.Length, budget - courseLength);
        return $"{course[..courseLength].TrimEnd('-')}-{team[..teamLength].TrimEnd('-')}";
    }

    public static string Repository(string subject, string group, Guid id) =>
        $"{RepositoryPrefix(subject, group)}-{id.ToString("N")[..8]}";

    // Only use words already public in the repo name. Recognise both generated words
    // before treating the leading part as a subject. Custom names are ambiguous.
    private static readonly HashSet<string> AdjectiveSlugs = Adjectives.Select(x => Slug(x, "")).ToHashSet();
    private static readonly HashSet<string> AnimalSlugs = Animals.Select(x => Slug(x, "")).ToHashSet();

    public static string? PublicSubject(string name, Guid projectId)
    {
        var parts = name.Split('-');
        if (parts.Length < 4 || parts[^1] != projectId.ToString("N")[..8] ||
            !AdjectiveSlugs.Contains(parts[^3]) || !AnimalSlugs.Contains(parts[^2])) return null;
        var subject = string.Join(" ", parts, 0, parts.Length - 3);
        return subject is "" or "projekt" ? null : char.ToUpperInvariant(subject[0]) + subject[1..];
    }

    private static string Slug(string text, string fallback)
    {
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        var value = text.Normalize().ToLowerInvariant().Replace("æ", "ae").Replace("ø", "oe").Replace("å", "aa")
            .Replace("c#", "csharp").Replace("f#", "fsharp").Replace("c++", "cplusplus")
            .Normalize(NormalizationForm.FormD);
        var result = new StringBuilder();
        foreach (var c in value)
        {
            if (char.IsAsciiLetterOrDigit(c)) result.Append(c);
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark &&
                result.Length > 0 && result[^1] != '-') result.Append('-');
        }
        return result.Length == 0 ? fallback : result.ToString().TrimEnd('-');
    }
}
