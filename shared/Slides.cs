using System.Text.RegularExpressions;

namespace Mercantec.Tech.Contracts;

public sealed partial record SlideDeck(
    string Slug, string Title, string Subject, string Level, string Description,
    string[] Keywords, string Cover, SlideInfo[] Slides)
{
    public string[] CharacterSlugs { get; init; } = [];

    public static bool IsAssetPath(string? path) => path is { Length: > 0 and <= 512 } && AssetPath().IsMatch(path);

    [GeneratedRegex(@"\A(?:[a-zA-Z0-9_-][a-zA-Z0-9_.-]*/)*[a-zA-Z0-9_-][a-zA-Z0-9_.-]*\.[a-zA-Z0-9]+\z")]
    private static partial Regex AssetPath();
}

public sealed record SlideInfo(string Id, string Title, string Thumbnail);
