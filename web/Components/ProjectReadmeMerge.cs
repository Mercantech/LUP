namespace Mercantec.Tech.Web.Components;

// Conservative three-way line merge. Multiple edits on a side are treated as one interval,
// so any uncertain overlap is shown for manual resolution and never silently discarded.
public static class ProjectReadmeMerge
{
    private sealed record Edit(int Start, int End, string[] Replacement);
    private static string[] Lines(string s) => s.ReplaceLineEndings("\n").Split('\n');
    private static Edit Difference(string[] source, string[] next)
    {
        int start = 0, tail = 0, length = Math.Min(source.Length, next.Length);
        while (start < length && source[start] == next[start]) start++;
        while (start + tail < length && source[^(tail + 1)] == next[^(tail + 1)]) tail++;
        return new(start, source.Length - tail, next[start..^tail]);
    }

    public static string ChangedLines(string source, string next)
    {
        var change = Difference(Lines(source), Lines(next));
        return change.Replacement.Length == 0 ? "(linjer fjernet)" : string.Join('\n', change.Replacement);
    }

    public static string Merge(string original, string latest, string draft)
    {
        if (latest == original || draft == latest) return draft;
        if (draft == original) return latest;
        var source = Lines(original);
        var left = Difference(source, Lines(latest));
        var right = Difference(source, Lines(draft));
        var first = left.Start <= right.Start ? left : right;
        var second = first == left ? right : left;
        var result = new List<string>(source[..first.Start]);
        if (first.End <= second.Start && first.Start != second.Start)
        {
            result.AddRange(first.Replacement);
            result.AddRange(source[first.End..second.Start]);
            result.AddRange(second.Replacement);
            result.AddRange(source[second.End..]);
        }
        else
        {
            var end = Math.Max(first.End, second.End);
            result.Add("<<<<<<< GitHub");
            result.AddRange(source[first.Start..left.Start]);
            result.AddRange(left.Replacement);
            result.AddRange(source[left.End..end]);
            result.Add("=======");
            result.AddRange(source[first.Start..right.Start]);
            result.AddRange(right.Replacement);
            result.AddRange(source[right.End..end]);
            result.Add(">>>>>>> Min kladde");
            result.AddRange(source[end..]);
        }
        return string.Join('\n', result);
    }
}
