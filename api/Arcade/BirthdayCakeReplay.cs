using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Arcade;

/// <summary>Fixed-step counterpart of birthday-cake-engine.js. Scores come only from replayed drops.</summary>
public static class BirthdayCakeReplay
{
    public const string RulesVersion = "birthday-cake-1";
    private const double Width = 360;
    private const double MinOverlap = 18;

    public static bool TryReplay(uint seed, ArcadeGameFinish request, out ArcadeGameResult? result)
    {
        result = null;
        if (!ArcadeGameReplay.ValidInput(request) || request.RulesVersion != RulesVersion
            || request.Inputs.Any(input => input.Action != "drop" || input.Value is not null)) return false;
        var game = new Game(seed);
        var index = 0;
        for (var step = 0; step <= request.Steps; step++)
        {
            while (index < request.Inputs.Count && request.Inputs[index].Step == step)
            {
                game.Drop();
                index++;
                if (!game.Over) continue;
                if (step != request.Steps || index != request.Inputs.Count) return false;
                result = new(game.Score, (long)step * ArcadeGameReplay.StepMs, game.Stacked);
                return true;
            }
            if (step < request.Steps) game.Advance();
        }
        return false;
    }

    private sealed class Game
    {
        private double topX = 70;
        private double width = 220;
        private double activeX;
        private uint random;
        private int direction = 1;
        private int combo;
        public int Score { get; private set; }
        public int Stacked { get; private set; }
        public bool Over { get; private set; }

        public Game(uint seed)
        {
            random = seed == 0 ? 0x6d2b79f5u : seed;
            Spawn();
        }

        private void Spawn()
        {
            random ^= random << 13;
            random ^= random >> 17;
            random ^= random << 5;
            var min = -width / 4;
            var max = Width - width * .75;
            activeX = min + (random / 4_294_967_296d) * (max - min);
            direction = (Stacked + 1) % 2 == 1 ? 1 : -1;
        }

        public void Advance()
        {
            var min = -width / 4;
            var max = Width - width * .75;
            var speed = Math.Min(325, 100 + Stacked * 9);
            activeX += direction * speed * (ArcadeGameReplay.StepMs / 1000d);
            if (activeX > max) { activeX = max - (activeX - max); direction = -1; }
            if (activeX < min) { activeX = min + (min - activeX); direction = 1; }
            activeX = Math.Clamp(activeX, min, max);
        }

        public void Drop()
        {
            var left = Math.Max(activeX, topX);
            var right = Math.Min(activeX + width, topX + width);
            var overlap = Math.Max(0, right - left);
            var perfect = Math.Abs(activeX - topX) <= Math.Max(2.5, 5 - Stacked * .07);
            if (overlap < MinOverlap) { Over = true; return; }
            var points = 10;
            if (perfect)
            {
                combo++;
                points = 20 + Math.Min(combo, 10) * 5;
            }
            else
            {
                combo = 0;
                topX = left;
                width = overlap;
            }
            Stacked++;
            Score += points;
            Spawn();
        }
    }
}
