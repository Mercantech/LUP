using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Arcade;

/// <summary>Deterministic counterpart of arcade-snake-engine.js, logo-colors-1.</summary>
internal static class SnakeReplay
{
    internal const string RulesVersion = "logo-colors-1";
    internal const int MaxSteps = 30_000;
    internal const int MaxTurns = 30_000;
    private const int BoardSize = 20;
    private const int TargetLength = 72;
    private static readonly int[] LogoPath =
    [
        52, 42, 43, 53, 54, 55, 45, 44, 34, 35, 25, 24, 14, 15, 5, 4, 3, 13, 12, 2,
        1, 0, 10, 11, 21, 20, 30, 31, 41, 40, 50, 51, 61, 60, 70, 71, 81, 80, 90, 91,
        92, 82, 83, 93, 94, 84, 85, 95, 96, 86, 87, 97,
        98, 99, 89, 88, 78, 79, 69, 68, 58, 59, 49, 48, 38, 39, 29, 28, 18, 19, 9, 8
    ];
    private static readonly Dictionary<int, char> Logo = LogoPath.Select((pixel, index) =>
        new KeyValuePair<int, char>((pixel / 10 + 5) * BoardSize + pixel % 10 + 5, Ink(index))).ToDictionary();

    internal static bool ValidInput(ArcadeSnakeFinish? request) => request is not null
        && request.RulesVersion is { Length: > 0 and <= 32 }
        && request.Steps is > 0 and <= MaxSteps
        && request.Turns is { Count: <= MaxTurns }
        && request.Turns.All(turn => turn is not null && turn.Step >= 0 && turn.Step < request.Steps
            && turn.Direction is "up" or "down" or "left" or "right");

    internal static string Hash(ArcadeSnakeFinish request) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request))));

    internal static bool TryReplay(uint seed, ArcadeSnakeFinish request, out ArcadeSnakeResult? result)
    {
        result = null;
        if (!ValidInput(request) || request.RulesVersion != RulesVersion) return false;
        var priorTurnStep = -1;
        foreach (var turn in request.Turns)
        {
            if (turn.Step <= priorTurnStep) return false;
            priorTurnStep = turn.Step;
        }

        var random = seed;
        var snake = new List<int>(TargetLength + 1) { 210, 209, 208 };
        var food = ChooseFood(snake, ref random);
        var direction = "right";
        var turnIndex = 0;
        var interval = 180;
        var score = 0;
        long elapsed = 0;
        for (var step = 0; step < request.Steps; step++)
        {
            if (turnIndex < request.Turns.Count && request.Turns[turnIndex].Step == step)
            {
                var next = request.Turns[turnIndex++].Direction;
                if (next == direction || Opposite(next, direction)) return false;
                direction = next;
            }
            var x = snake[0] % BoardSize;
            var y = snake[0] / BoardSize;
            switch (direction)
            {
                case "up": y--; break;
                case "down": y++; break;
                case "left": x--; break;
                case "right": x++; break;
            }
            var head = y * BoardSize + x;
            var grows = snake.Count < TargetLength && head == food;
            var bodyCount = grows ? snake.Count : snake.Count - 1;
            var collided = x < 0 || x >= BoardSize || y < 0 || y >= BoardSize
                || snake.Take(bodyCount).Contains(head);
            elapsed += interval;
            if (collided)
            {
                if (step + 1 != request.Steps) return false;
                result = new(score, elapsed, false);
                return true;
            }
            snake.Insert(0, head);
            if (!grows) snake.RemoveAt(snake.Count - 1);
            if (grows)
            {
                score += 10;
                interval = Math.Max(120, 180 - score / 10 * 2);
                // The final growth does not consume another random sample.
                food = snake.Count == TargetLength ? -1 : ChooseFood(snake, ref random);
            }
            if (snake.Count == TargetLength)
            {
                interval = 220;
                var won = snake.Select((cell, index) => Logo.TryGetValue(cell, out var ink) && ink == Ink(index)).All(matches => matches);
                if (won)
                {
                    if (step + 1 != request.Steps) return false;
                    result = new(score, elapsed, true);
                    return true;
                }
            }
        }
        // A running or paused board is not a publishable result.
        return false;
    }

    private static int ChooseFood(List<int> snake, ref uint random)
    {
        var occupied = snake.ToHashSet();
        var available = new List<int>(BoardSize * BoardSize - snake.Count);
        for (var cell = 0; cell < BoardSize * BoardSize; cell++)
            if (!occupied.Contains(cell)) available.Add(cell);
        random = unchecked(random * 1_664_525u + 1_013_904_223u);
        var index = (int)(((ulong)random * (ulong)available.Count) / 4_294_967_296UL);
        return available[index];
    }

    private static char Ink(int index) => index < 20 ? 'p' : index < 52 ? 'l' : 'u';
    private static bool Opposite(string first, string second) => (first, second) is
        ("up", "down") or ("down", "up") or ("left", "right") or ("right", "left");
}
