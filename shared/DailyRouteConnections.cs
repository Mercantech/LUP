namespace Mercantec.Tech.Contracts;

public static class DailyRouteConnections
{
    public static IReadOnlyList<string> FindPath(DailyRouteDay route, IEnumerable<string> revealedCodes)
    {
        var revealed = revealedCodes.ToHashSet(StringComparer.Ordinal);
        revealed.Add(route.StartCode);
        revealed.Add(route.GoalCode);
        var graph = route.Countries.Where(country => revealed.Contains(country.Code)).ToDictionary(country => country.Code);
        var parent = new Dictionary<string, string?> { [route.StartCode] = null };
        var pending = new Queue<string>();
        pending.Enqueue(route.StartCode);
        while (pending.TryDequeue(out var current))
        {
            if (current == route.GoalCode)
            {
                var path = new List<string>();
                for (string? code = current; code is not null; code = parent[code]) path.Add(code);
                path.Reverse();
                return path;
            }
            if (!graph.TryGetValue(current, out var country)) continue;
            // Give equal-length paths the same outcome on server and in local practice.
            foreach (var next in country.Borders.Order(StringComparer.Ordinal))
                if (graph.TryGetValue(next, out var neighbor) && neighbor.Borders.Contains(current)
                    && parent.TryAdd(next, current)) pending.Enqueue(next);
        }
        return [];
    }

    public static int CountExtra(IEnumerable<string> revealedCodes, IReadOnlyList<string> path) =>
        revealedCodes.Except(path, StringComparer.Ordinal).Count();
}
