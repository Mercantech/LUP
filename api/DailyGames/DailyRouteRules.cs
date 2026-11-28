using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.DailyGames;

internal static class DailyRouteRules
{
    private sealed record Region(string Id, string Name, DailyRouteCountry[] Countries);
    private sealed record Pair(string Start, string Goal, int Crossings);
    private sealed record Board(Region Region, Pair[] Pairs);

    private static readonly Board[] Boards = LoadBoards();

    internal static DailyPuzzleData Create(int dayNumber, byte[] key)
    {
        var board = Boards[dayNumber % Boards.Length];
        var seed = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(
            "daily-route:" + dayNumber.ToString(CultureInfo.InvariantCulture)));
        var index = (int)(BinaryPrimitives.ReadUInt32LittleEndian(seed) % (uint)board.Pairs.Length);
        var pair = board.Pairs[index];
        var region = board.Region;
        var route = new DailyRouteDay(region.Id, region.Name, pair.Start, pair.Goal, region.Countries);
        return new(DailyGameHosts.Route, region.Name, Route: route, ShortestCrossings: pair.Crossings);
    }

    private static Board[] LoadBoards()
    {
        using var stream = typeof(DailyRouteRules).Assembly.GetManifestResourceStream("daily-games/route-regions.json")
            ?? throw new InvalidDataException("Rutekortet mangler.");
        var regions = JsonSerializer.Deserialize<Region[]>(stream, JsonSerializerOptions.Web);
        if (regions is null || regions.Length == 0) throw new InvalidDataException("Rutekortet er tomt.");
        return regions.Select(CreateBoard).ToArray();
    }

    private static Board CreateBoard(Region region)
    {
        var neighbors = region.Countries.ToDictionary(country => country.Code, country => country.Borders);
        foreach (var (code, borders) in neighbors)
            if (borders.Any(next => next == code || !neighbors.TryGetValue(next, out var back) || !back.Contains(code)))
                throw new InvalidDataException($"Ugyldig landegrænse ved {code}.");

        var pairs = new List<Pair>();
        foreach (var start in neighbors.Keys)
        {
            var visited = new HashSet<string> { start };
            var pending = new Queue<(string Code, int Distance)>();
            pending.Enqueue((start, 0));
            while (pending.TryDequeue(out var current))
            {
                if (current.Distance >= 2) pairs.Add(new(start, current.Code, current.Distance));
                if (current.Distance == 6) continue;
                foreach (var next in neighbors[current.Code])
                    if (visited.Add(next)) pending.Enqueue((next, current.Distance + 1));
            }
        }
        if (pairs.Count == 0) throw new InvalidDataException($"Ingen spilbare ruter i {region.Name}.");
        return new Board(region, pairs.ToArray());
    }

    internal static (DailyGameStatus, string?) Travel(DailyPuzzleData puzzle, DailyPlayState state, string? destination)
    {
        var route = puzzle.Route!;
        var path = state.RoutePath ?? [route.StartCode];
        var current = route.Countries.First(country => country.Code == path[^1]);
        var next = route.Countries.FirstOrDefault(country => country.Code == destination);
        if (next is null || !current.Borders.Contains(next.Code) || !next.Borders.Contains(current.Code))
            return (DailyGameStatus.Playing, "invalid_border");

        path.Add(next.Code);
        state.RoutePath = path;
        if (next.Code != route.GoalCode) return (DailyGameStatus.Playing, null);
        state.ShortestCrossings = puzzle.ShortestCrossings;
        return (DailyGameStatus.Won, null);
    }
}
