using Mercantec.Tech.Contracts.City;
using Cell = (int X, int Y);

namespace Mercantec.Tech.Web.Components.CityGame;

public static class CityRoutes
{
    private static readonly Cell[] Steps = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    public static string? Find(CityBuilding from, CityBuilding to, IReadOnlyList<CityTile> tiles)
    {
        var roads = tiles.Where(t => t.Kind == "road").Select(t => (t.X, t.Y)).ToHashSet();
        var destinations = Entrances(to, roads).ToHashSet();
        if (destinations.Count == 0) return null;

        var queue = new Queue<Cell>();
        var previous = new Dictionary<Cell, Cell?>();
        foreach (var start in Entrances(from, roads))
        {
            queue.Enqueue(start);
            previous[start] = null;
        }

        while (queue.TryDequeue(out var cell))
        {
            if (destinations.Contains(cell))
            {
                var route = new Stack<string>();
                for (Cell? point = cell; point is { } p; point = previous[p])
                    route.Push($"{p.X},{p.Y}");
                return string.Join(' ', route);
            }

            foreach (var step in Steps)
            {
                Cell next = (cell.X + step.X, cell.Y + step.Y);
                if (roads.Contains(next) && previous.TryAdd(next, cell))
                    queue.Enqueue(next);
            }
        }
        return null;
    }

    private static IEnumerable<Cell> Entrances(CityBuilding site, HashSet<Cell> roads)
    {
        // On a 3×2 plot the middle road touches both ends of a long side.
        // Without it, either end can lead to a separate network.
        foreach (int y in new[] { site.Y + CityCatalog.Height, site.Y - 1 })
        {
            int middle = site.X + CityCatalog.Width / 2;
            if (roads.Contains((middle, y))) yield return (middle, y);
            else
                for (int x = site.X; x < site.X + CityCatalog.Width; x++)
                    if (roads.Contains((x, y))) yield return (x, y);
        }

        foreach (int x in new[] { site.X - 1, site.X + CityCatalog.Width })
            for (int y = site.Y; y < site.Y + CityCatalog.Height; y++)
                if (roads.Contains((x, y))) yield return (x, y);
    }
}
