using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Arcade;

internal static class ArcadeGameReplay
{
    internal const int MaxSteps = 180_000;
    internal const int MaxInputs = 50_000;
    internal const int StepMs = 20;

    internal static string? Version(string game) => game switch
    {
        "stack" => LogoStackReplay.RulesVersion,
        "breaker" => PixelBreakerReplay.RulesVersion,
        "cake" => BirthdayCakeReplay.RulesVersion,
        _ => null
    };

    internal static bool ValidInput(ArcadeGameFinish? request)
    {
        if (request is null || request.RulesVersion is not { Length: > 0 and <= 32 }
            || request.Steps is < 0 or > MaxSteps || request.Inputs is not { Count: <= MaxInputs }) return false;
        var previous = 0;
        foreach (var input in request.Inputs)
        {
            if (input is null || input.Step < previous || input.Step > request.Steps
                || input.Action is not { Length: > 0 and <= 16 }) return false;
            previous = input.Step;
        }
        return true;
    }

    internal static bool TryReplay(string game, uint seed, ArcadeGameFinish request, out ArcadeGameResult? result)
    {
        result = null;
        return game switch
        {
            "stack" => LogoStackReplay.TryReplay(seed, request, out result),
            "breaker" => PixelBreakerReplay.TryReplay(seed, request, out result),
            "cake" => BirthdayCakeReplay.TryReplay(seed, request, out result),
            _ => false
        };
    }

    internal static string Hash(ArcadeGameFinish request) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request))));
}
