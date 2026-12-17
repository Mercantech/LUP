using System.Text.RegularExpressions;

namespace Mercantec.Tech.Contracts;

public static partial class EmojiShortcode
{
    [GeneratedRegex(@"(?<![\p{L}\p{N}_]):([a-zA-Z0-9_-]{2,32}):", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    public static MatchCollection Matches(string text) => Pattern().Matches(text);
}
