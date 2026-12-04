using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Arcade;

/// <summary>Fixed-step counterpart of logo-stack-engine.js. Results come only from replayed inputs.</summary>
public static class LogoStackReplay
{
    public const string RulesVersion = "logo-stack-1";
    private const int Width = 10;
    private const int Height = 20;
    private static readonly Cell[][] Shapes =
    [
        [new(0, 0), new(0, 1), new(0, 2), new(1, 2)],
        [new(0, 0), new(2, 0), new(0, 1), new(1, 1), new(2, 1)],
        [new(0, 0), new(1, 0), new(0, 1), new(1, 1), new(0, 2)]
    ];
    private static readonly Cell[] Kicks = [new(0, 0), new(-1, 0), new(1, 0), new(-2, 0), new(2, 0), new(0, -1), new(0, -2)];
    private static readonly int[] RowPoints = [0, 100, 300, 500, 800];

    public static bool TryReplay(uint seed, ArcadeGameFinish request, out ArcadeGameResult? result)
    {
        result = null;
        if (!ArcadeGameReplay.ValidInput(request) || request.RulesVersion != RulesVersion
            || request.Inputs.Any(input => input.Value is not null || input.Action is not ("left" or "right" or "rotate" or "down" or "drop"))) return false;
        var game = new Game(seed);
        var index = 0;
        for (var step = 0; step <= request.Steps; step++)
        {
            while (index < request.Inputs.Count && request.Inputs[index].Step == step)
            {
                game.Apply(request.Inputs[index++].Action);
                if (!game.Over) continue;
                if (step != request.Steps || index != request.Inputs.Count) return false;
                result = new(game.Score, (long)request.Steps * ArcadeGameReplay.StepMs, game.Level);
                return true;
            }
            if (step == request.Steps) break;
            game.Advance();
            if (!game.Over) continue;
            if (step + 1 != request.Steps || index != request.Inputs.Count) return false;
            result = new(game.Score, (long)request.Steps * ArcadeGameReplay.StepMs, game.Level);
            return true;
        }
        return false;
    }

    private readonly record struct Cell(int X, int Y);

    private sealed class Game
    {
        private readonly List<char[]> board = Enumerable.Range(0, Height).Select(_ => new char[Width]).ToList();
        private readonly List<int> bag = [];
        private uint random;
        private Cell[] cells = [];
        private int kind;
        private int next;
        private int x;
        private int y;
        private int gravityMs;
        private int intervalMs = 800;
        private int lines;
        public int Score { get; private set; }
        public int Level { get; private set; } = 1;
        public bool Over { get; private set; }

        public Game(uint seed)
        {
            random = seed;
            next = TakeKind();
            Spawn();
        }

        private int TakeKind()
        {
            if (bag.Count == 0)
            {
                bag.AddRange([0, 1, 2]);
                for (var index = bag.Count - 1; index > 0; index--)
                {
                    random = unchecked(random * 1_664_525u + 1_013_904_223u);
                    var swap = (int)(((ulong)random * (ulong)(index + 1)) / 4_294_967_296UL);
                    (bag[index], bag[swap]) = (bag[swap], bag[index]);
                }
            }
            var value = bag[0];
            bag.RemoveAt(0);
            return value;
        }

        private void Spawn()
        {
            kind = next;
            cells = Shapes[kind].ToArray();
            x = (Width - (cells.Max(cell => cell.X) + 1)) / 2;
            y = -1;
            next = TakeKind();
            if (!CanPlace(x, y, cells)) Over = true;
        }

        private bool CanPlace(int left, int top, Cell[] shape) => shape.All(cell =>
        {
            var col = left + cell.X;
            var row = top + cell.Y;
            return col >= 0 && col < Width && row < Height && (row < 0 || board[row][col] == '\0');
        });

        public void Apply(string action)
        {
            switch (action)
            {
                case "left": if (CanPlace(x - 1, y, cells)) x--; break;
                case "right": if (CanPlace(x + 1, y, cells)) x++; break;
                case "rotate": Rotate(); break;
                case "down": DropOne(awardPoint: true); break;
                case "drop":
                    var previous = y;
                    while (CanPlace(x, y + 1, cells)) y++;
                    Score += (y - previous) * 2;
                    Lock();
                    break;
            }
        }

        private void Rotate()
        {
            var height = cells.Max(cell => cell.Y) + 1;
            var rotated = cells.Select(cell => new Cell(height - 1 - cell.Y, cell.X)).ToArray();
            foreach (var kick in Kicks)
            {
                if (!CanPlace(x + kick.X, y + kick.Y, rotated)) continue;
                cells = rotated;
                x += kick.X;
                y += kick.Y;
                break;
            }
        }

        public void Advance()
        {
            gravityMs += ArcadeGameReplay.StepMs;
            if (gravityMs < intervalMs) return;
            gravityMs -= intervalMs;
            DropOne(awardPoint: false);
        }

        private void DropOne(bool awardPoint)
        {
            if (CanPlace(x, y + 1, cells))
            {
                y++;
                if (awardPoint) Score++;
            }
            else Lock();
        }

        private void Lock()
        {
            gravityMs = 0;
            if (cells.Any(cell => y + cell.Y < 0))
            {
                Over = true;
                return;
            }
            var ink = "lup"[kind];
            foreach (var cell in cells) board[y + cell.Y][x + cell.X] = ink;
            var full = board.Where(row => row.All(cell => cell != '\0')).ToArray();
            if (full.Length > 0)
            {
                Score += RowPoints[Math.Min(full.Length, 4)] * Level;
                var colors = full.SelectMany(row => row).ToHashSet();
                if (colors.Contains('l') && colors.Contains('u') && colors.Contains('p')) Score += 250;
                lines += full.Length;
                Level = 1 + lines / 10;
                intervalMs = Math.Max(100, 800 - (Level - 1) * 65);
                board.RemoveAll(row => row.All(cell => cell != '\0'));
                board.InsertRange(0, full.Select(_ => new char[Width]));
            }
            Spawn();
        }
    }
}
