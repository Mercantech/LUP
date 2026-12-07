using System.Text.Json.Serialization;

namespace Mercantec.Tech.Contracts;

public sealed record ArcadeGameStart(Guid Id, uint Seed, string RulesVersion, DateTimeOffset ExpiresAt);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ArcadeGameInput([property: JsonRequired] int Step, [property: JsonRequired] string Action, int? Value = null);

// The API derives identity, score and active duration from the recorded inputs.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ArcadeGameFinish([property: JsonRequired] string RulesVersion,
    [property: JsonRequired] int Steps, [property: JsonRequired] IReadOnlyList<ArcadeGameInput> Inputs);

public sealed record ArcadeGameResult(int Score, long DurationMs, int Level);
public sealed record ArcadeGameEntry(int Rank, string DisplayName, int Score, long DurationMs, int Level, bool IsMe);
public sealed record ArcadeGameLeaderboard(IReadOnlyList<ArcadeGameEntry> Points, ArcadeGameEntry? Me = null);
