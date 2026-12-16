using System.Text;
using System.Text.RegularExpressions;

namespace Mercantec.Tech.Api.Learning;

/// <summary>Extract a bounded amount of prose for the illustration, without forwarding
/// the original Markdown, code, contact details or resource URLs to the image model.</summary>
internal static class ProjectCoverSource
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking;
    private static readonly Regex Hidden = new(
        @"(?s)<!--.*?(?:-->|$)|```.*?(?:```|$)|~~~.*?(?:~~~|$)|`[^`]*(?:`|$)|!\[[^\]]*\]\([^)]*\)|\]\([^)]*\)|<[^>]*>", Options);
    private static readonly Regex Sensitive = new(
        @"(?:password|passwd|kodeord|adgangskode|api[-_ ]?key|secret|token|private[-_ ]?key|authorization|bearer|connectionstring|github_pat_|gh[pousr]_|\bsk-\w{8}|\b(?:kontakt|contact|forfatter|author|deltagere|contributors|medlemmer)\b)", Options);
    private static readonly Regex Word = new(
        @"^\.?[\p{L}][\p{L}\p{M}\d]*(?:[-'][\p{L}\p{M}\d]+)*(?:#|\+\+)?$", Options);

    internal static string Excerpt(string? text, int limit = 1000)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        // Keep the processing budget independent of repository file size. Only
        // natural-language words are kept, with room for names like C# and .NET.
        var source = Hidden.Replace(text[..Math.Min(text.Length, 12000)], " ");
        var result = new StringBuilder(limit);
        foreach (var line in source.AsSpan().EnumerateLines())
        {
            if (line.StartsWith("    ") || line.StartsWith("\t") || Sensitive.IsMatch(line)) continue;
            foreach (var token in line.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                var word = token.Trim('*', '_', ',', ':', ';', '!', '?', '"', '(', ')', '[', ']').TrimEnd('.');
                if (word.Length is 0 or > 40 || !Word.IsMatch(word)) continue;
                if (result.Length + word.Length + 1 > limit) return result.ToString();
                if (result.Length != 0) result.Append(' ');
                result.Append(word);
            }
        }
        return result.ToString();
    }
}
