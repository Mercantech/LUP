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

    // Cover assets use the vocabulary order, starting at 0 for projects and 32 for roulette.
    private const int RouletteOffset = 32;
    private static readonly string[] AdjectiveSlugs = Slugs(Adjectives);
    private static readonly string[] AnimalSlugs = Slugs(Animals);
    private static readonly string[] StartSlugs = Slugs(RouletteNameCatalog.Starts);
    private static readonly string[] EndSlugs = Slugs(RouletteNameCatalog.Ends);
    private static string[] Slugs(IEnumerable<string> words) => words.Select(x => Slug(x, "")).ToArray();

    public static (int Scene, int Mascot)? Cover(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        return FindCover(name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries), fromRepository: false);
    }

    // Guest cards have only the public repository name. Require a subject and an eight-digit hex suffix.
    public static (int Scene, int Mascot)? PublicCover(string? repositoryName)
    {
        if (repositoryName is null or { Length: > 100 } ||
            repositoryName.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')) return null;
        var parts = repositoryName.Split('-');
        if (parts.Length < 3 || parts.Any(string.IsNullOrEmpty) ||
            parts[^1].Length != 8 || !parts[^1].All(char.IsAsciiHexDigit)) return null;
        return FindCover(parts.AsSpan(1, parts.Length - 2), fromRepository: true);
    }

    private static (int Scene, int Mascot)? FindCover(ReadOnlySpan<string> parts, bool fromRepository)
    {
        var last = parts[^1];
        if (parts.Length == 1 || fromRepository)
        {
            var starts = fromRepository ? StartSlugs : RouletteNameCatalog.Starts;
            var ends = fromRepository ? EndSlugs : RouletteNameCatalog.Ends;
            for (var i = 0; i < starts.Count; i++)
            {
                if (!last.StartsWith(starts[i], StringComparison.OrdinalIgnoreCase)) continue;
                var j = WordIndex(ends, last.AsSpan(starts[i].Length));
                if (j >= 0) return (RouletteOffset + i, RouletteOffset + j);
            }
        }
        if (parts.Length < 2) return null;

        // The roulette falls back to "Stjernehold abcde" if it cannot find an unused name.
        if ((parts.Length == 2 || fromRepository) && parts[^2].Equals("Stjernehold", StringComparison.OrdinalIgnoreCase)
            && last.Length == 5 && int.TryParse(last, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var seed))
            return (RouletteOffset + seed % RouletteNameCatalog.Starts.Count, RouletteOffset + 12); // Stjerneskuddene

        // HoldGroups may prepend a teacher's prefix. Group() numbers repeats starting at 2.
        if (parts.Length > 2 && last[0] != '0' &&
            int.TryParse(last, NumberStyles.None, CultureInfo.InvariantCulture, out var copy) && copy >= 2)
            parts = parts[..^1];
        var scene = WordIndex(fromRepository ? AdjectiveSlugs : Adjectives, parts[^2]);
        var mascot = WordIndex(fromRepository ? AnimalSlugs : Animals, parts[^1]);
        return scene >= 0 && mascot >= 0 ? (scene, mascot) : null;
    }

    private static int WordIndex(IReadOnlyList<string> words, ReadOnlySpan<char> word)
    {
        for (var i = 0; i < words.Count; i++)
            if (word.Equals(words[i], StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    // Only use words already public in the repo name. Recognise both generated words
    // before treating the leading part as a subject. Custom names are ambiguous.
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
