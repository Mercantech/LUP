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
    private static readonly IReadOnlyList<DailyRouteOption> WorldCountries = LoadData<DailyRouteOption[]>("route-countries");
    private static readonly HashSet<string> GuessCodes = WorldCountries.Select(country => country.Code).ToHashSet(StringComparer.Ordinal);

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
        var regions = LoadData<Region[]>("route-regions");
        if (regions.Length == 0) throw new InvalidDataException("Rutekortet er tomt.");
        return regions.Select(CreateBoard).ToArray();
    }

    private static T LoadData<T>(string name)
    {
        using var stream = typeof(DailyRouteRules).Assembly.GetManifestResourceStream($"daily-games/{name}.json")
            ?? throw new InvalidDataException($"Rutefilen {name} mangler.");
        return JsonSerializer.Deserialize<T>(stream, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException($"Rutefilen {name} er tom.");
    }

    internal static DailyRouteDay ForGuessing(DailyRouteDay route, bool finished, IReadOnlyList<string>? revealed = null) => route with
    {
        Catalog = WorldCountries,
        Countries = finished ? route.Countries : route.Countries.Select(country => country with
        {
            Borders = revealed?.Contains(country.Code) == true ? country.Borders.Where(revealed.Contains).ToArray() : []
        }).ToArray()
    };

    internal static DailyGameStatus ConvertToConnection(DailyPuzzleData puzzle, DailyPlayState state)
    {
        state.RouteGuesses ??= state.GetRouteGuesses();
        state.RevealedCodes = state.GetRevealedCodes(puzzle.Route!);
        return ResolveConnection(puzzle, state);
    }

    internal static (DailyGameStatus? Status, string? Error) Connect(DailyPuzzleData puzzle, DailyPlayState state, string? code)
    {
        if (code is null || !GuessCodes.Contains(code)) return (null, "unknown_country");
        if (state.RevealedCodes is null && state.RoutePath is not null)
        {
            // A client may submit directly before reloading a legacy round.
            var converted = ConvertToConnection(puzzle, state);
            if (converted == DailyGameStatus.Won || state.RevealedCodes!.Contains(code)) return (converted, null);
        }
        state.RevealedCodes ??= state.GetRevealedCodes(puzzle.Route!);
        if (state.RevealedCodes.Contains(code)) return (null, null);
        state.RevealedCodes.Add(code);
        return (ResolveConnection(puzzle, state), null);
    }

    private static DailyGameStatus ResolveConnection(DailyPuzzleData puzzle, DailyPlayState state)
    {
        var route = puzzle.Route!;
        state.RoutePath = DailyRouteConnections.FindPath(route, state.RevealedCodes!).ToList();
        if (state.RoutePath.Count == 0) return DailyGameStatus.Playing;
        state.ShortestCrossings = puzzle.ShortestCrossings;
        return DailyGameStatus.Won;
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

    internal static (DailyGameStatus, string?) Travel(DailyPuzzleData puzzle, DailyPlayState state,
        string? destination, bool guessMode)
    {
        var route = puzzle.Route!;
        var path = state.RoutePath ?? [route.StartCode];
        var current = route.Countries.First(country => country.Code == path[^1]);
        if (destination is null) return (DailyGameStatus.Playing, guessMode ? "unknown_country" : "invalid_border");
        var next = route.Countries.FirstOrDefault(country => country.Code == destination);
        var neighbor = next is not null && current.Borders.Contains(next.Code) && next.Borders.Contains(current.Code);
        if (!neighbor)
        {
            if (!guessMode) return (DailyGameStatus.Playing, "invalid_border");
            if (!GuessCodes.Contains(destination)) return (DailyGameStatus.Playing, "unknown_country");
        }

        state.RouteGuesses ??= state.GetRouteGuesses();
        state.RouteGuesses.Add(new(current.Code, destination, neighbor));
        state.RoutePath = path;
        if (!neighbor) return (DailyGameStatus.Playing, null);
        path.Add(destination);
        if (destination != route.GoalCode) return (DailyGameStatus.Playing, null);
        state.ShortestCrossings = puzzle.ShortestCrossings;
        return (DailyGameStatus.Won, null);
    }
}
