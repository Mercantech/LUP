using System.Text.RegularExpressions;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Web.Emojis;

public readonly record struct EmojiTextPart(string Text, CustomEmojiItem? Emoji);

public static class EmojiTextParts
{
    public static IReadOnlyList<EmojiTextPart> Split(string? text, IEnumerable<CustomEmojiItem> emojis) =>
        Split(text, Index(emojis));

    internal static IReadOnlyDictionary<string, CustomEmojiItem> Index(IEnumerable<CustomEmojiItem> emojis)
    {
        var map = new Dictionary<string, CustomEmojiItem>(StringComparer.Ordinal);
        foreach (var emoji in emojis)
            map.TryAdd(emoji.Name, emoji);
        return map;
    }

    internal static IReadOnlyList<EmojiTextPart> Split(string? text, IReadOnlyDictionary<string, CustomEmojiItem> map)
    {
        text ??= "";
        var parts = new List<EmojiTextPart>();
        var index = 0;
        foreach (Match match in EmojiShortcode.Matches(text))
        {
            if (!map.TryGetValue(match.Groups[1].Value.ToLowerInvariant(), out var emoji)) continue;
            if (match.Index > index) parts.Add(new(text[index..match.Index], null));
            parts.Add(new("", emoji));
            index = match.Index + match.Length;
        }
        if (index < text.Length || parts.Count == 0) parts.Add(new(text[index..], null));
        return parts;
    }
}
