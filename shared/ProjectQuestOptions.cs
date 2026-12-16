using System.Text;
using System.Text.RegularExpressions;

namespace Mercantec.Tech.Contracts;

public sealed record ProjectQuestOptions(bool Readme = true, int ReadmeWords = 100, bool Image = true,
    bool Video = true, bool Description = true)
{
    public const int DescriptionWords = 30;
    public const int MinReadmeWords = 10;
    public const int MaxReadmeWords = 2000;
}

public sealed record ProjectQuestSettings(ProjectQuestOptions Options, int Version, bool CustomVideo);

/// <summary>Same count in the editor and on the server. Count prose, including link labels,
/// but skip Markdown code, comments, web addresses, image markup and bare numbers.</summary>
public static class ProjectQuestWords
{
    private static readonly Regex Markup = new(
        @"!\[[^\]\r\n]*\](?:\([^)\r\n]*\)|\[[^\]\r\n]*\])?|\]\([^)\r\n]*\)|https?://\S+|www\.\S+|<[^>\r\n]+>|&(?:#\d+|[a-z]+);",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static readonly Regex Word = new(
        @"\p{L}[\p{L}\p{M}\d]*(?:[-’'][\p{L}\p{M}\d]+)*", RegexOptions.NonBacktracking);

    public static bool HasEnough(string? markdown, int minWords) => minWords > 0 && Count(markdown) >= minWords;

    public static int Count(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return 0;
        var count = 0;
        var comment = false;
        int code = 0, fence = 0;
        char marker = default;
        var prose = new StringBuilder();
        foreach (var raw in markdown.AsSpan().EnumerateLines())
        {
            var line = raw.TrimStart();
            if (line.IsEmpty) { code = 0; continue; }
            var run = line.Length - line.TrimStart(line[0]).Length;
            if (fence > 0)
            {
                if (line[0] == marker && run >= fence && line[run..].Trim().IsEmpty) fence = 0;
                continue;
            }
            if (!comment && line[0] is '`' or '~' && run >= 3)
            {
                marker = line[0];
                fence = run;
                code = 0;
                continue;
            }
            if (!comment && (raw.StartsWith("    ") || raw[0] == '\t')) continue;
            prose.Clear();
            for (var i = 0; i < line.Length;)
            {
                if (comment)
                {
                    var end = line[i..].IndexOf("-->");
                    if (end < 0) break;
                    i += end + 3;
                    comment = false;
                }
                else if (line[i] == '`')
                {
                    var ticks = line[i..].Length - line[i..].TrimStart('`').Length;
                    if (code == 0) code = ticks;
                    else if (code == ticks) code = 0;
                    prose.Append(' ');
                    i += ticks;
                }
                else if (code == 0 && line[i..].StartsWith("<!--"))
                {
                    comment = true;
                    prose.Append(' ');
                    i += 4;
                }
                else
                {
                    if (code == 0) prose.Append(line[i]);
                    i++;
                }
            }
            count += Word.Count(Markup.Replace(prose.ToString(), " "));
        }
        return count;
    }
}
