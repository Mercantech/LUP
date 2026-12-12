using System.Collections.Frozen;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Slides;

/// <summary>One immutable build snapshot shared by the gallery, search and authenticated file routes.</summary>
internal static partial class SlideCatalog
{
    private static readonly System.Reflection.Assembly Assembly = typeof(SlideCatalog).Assembly;
    private static readonly FrozenDictionary<string, string> Resources = Assembly.GetManifestResourceNames()
        .Where(name => name.StartsWith("slides/", StringComparison.Ordinal))
        .ToFrozenDictionary(name => name["slides/".Length..].Replace('\\', '/'), StringComparer.Ordinal);

    public static IReadOnlyList<SlideDeck> Decks { get; } = Load();
    private static readonly FrozenSet<string> Published = Decks.Select(deck => deck.Slug).ToFrozenSet(StringComparer.Ordinal);

    private static IReadOnlyList<SlideDeck> Load()
    {
        using var stream = Open("catalog.json") ?? throw new InvalidDataException("Missing slides catalogue.");
        var decks = JsonSerializer.Deserialize<SlideDeck[]>(stream, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("Invalid slides catalogue.");
        var slugs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var deck in decks)
        {
            if (deck is not { Slug: not null and not "shared", Title.Length: > 0, Subject.Length: > 0,
                    Level.Length: > 0, Description: not null, Keywords: not null, Slides.Length: > 0 }
                || !Slug().IsMatch(deck.Slug) || !slugs.Add(deck.Slug)
                || !Resources.ContainsKey($"{deck.Slug}/index.html") || !HasPreview(deck.Slug, deck.Cover))
                throw new InvalidDataException($"Invalid or incomplete slide deck: {deck?.Slug}");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var slide in deck.Slides)
                if (slide is not { Id: not null, Title.Length: > 0 } || !Slug().IsMatch(slide.Id)
                    || !ids.Add(slide.Id) || !HasPreview(deck.Slug, slide.Thumbnail))
                    throw new InvalidDataException($"Invalid slide in {deck.Slug}: {slide?.Id}");
        }
        return Array.AsReadOnly(decks);
    }

    public static bool IsPublished(string slug) => Published.Contains(slug);

    public static Stream? Document(string slug) =>
        Published.Contains(slug) ? Open($"{slug}/index.html") : null;

    public static Stream? Asset(string slug, string path) =>
        (slug == "shared" || Published.Contains(slug)) && SlideDeck.IsAssetPath(path)
            ? Open($"{slug}/{path}") : null;

    private static bool HasPreview(string slug, string? path) =>
        SlideDeck.IsAssetPath(path) && Resources.ContainsKey($"{slug}/{path}");

    private static Stream? Open(string key) =>
        Resources.TryGetValue(key, out var resource) ? Assembly.GetManifestResourceStream(resource) : null;

    [GeneratedRegex(@"\A[a-z0-9]+(?:-[a-z0-9]+)*\z")]
    private static partial Regex Slug();
}
