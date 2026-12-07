using System.Text.Json.Serialization;

namespace Mercantec.Tech.Contracts;

public sealed record ArcadeSnakeStart(Guid Id, uint Seed, string RulesVersion, DateTimeOffset ExpiresAt);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ArcadeSnakeTurn([property: JsonRequired] int Step, [property: JsonRequired] string Direction);

// A result is calculated by the API from these inputs; score, identity and duration are never submitted.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ArcadeSnakeFinish([property: JsonRequired] string RulesVersion,
    [property: JsonRequired] int Steps, [property: JsonRequired] IReadOnlyList<ArcadeSnakeTurn> Turns);

public sealed record ArcadeSnakeResult(int Score, long DurationMs, bool Won);
public sealed record ArcadeSnakeEntry(int Rank, string DisplayName, int Score, long DurationMs, bool Won, bool IsMe);
public sealed record ArcadeSnakeLeaderboard(IReadOnlyList<ArcadeSnakeEntry> Points, IReadOnlyList<ArcadeSnakeEntry> Times, ArcadeSnakeEntry? Me = null);
