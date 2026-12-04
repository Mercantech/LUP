using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Arcade;

/// <summary>Fixed-20ms deterministic port of pixel-breaker-engine.js. No client score or elapsed time is trusted.</summary>
public static class PixelBreakerReplay
{
    public const string RulesVersion = "pixel-breaker-1";
    public const int StepMs = 20;
    public const int MaxSteps = 180_000;
    public const int MaxInputs = 50_000;
    private const double Size = 600;
    private const double BaseWidth = 108;
    private const double Radius = 7;
    private static readonly string[] Logo =
    [
        "llpppp..uu", "llpppp..uu", "ll..pp..uu", "ll..pp..uu", "llpppp..uu",
        "llpppp..uu", "ll......uu", "ll......uu", "lllllllluu", "lllllllluu"
    ];
    private static readonly string[] DropKinds = ["wide", "multi", "blast"];

    public static bool TryReplay(uint seed, ArcadeGameFinish request, out ArcadeGameResult? result)
    {
        result = null;
        if (!ArcadeGameReplay.ValidInput(request) || request.RulesVersion != RulesVersion || request.Steps <= 0) return false;
        foreach (var input in request.Inputs)
        {
            var valid = input.Action switch
            {
                "launch" => input.Value is null,
                "paddle" => input.Value is >= 0 and <= 6000,
                "axis" => input.Value is >= -1 and <= 1,
                _ => false
            };
            if (!valid) return false;
        }
        var game = new Game(seed);
        var inputIndex = 0;
        var axis = 0;
        for (var step = 0; step <= request.Steps; step++)
        {
            while (inputIndex < request.Inputs.Count && request.Inputs[inputIndex].Step == step)
            {
                var input = request.Inputs[inputIndex++];
                switch (input.Action)
                {
                    case "launch": Launch(game); break;
                    case "paddle": MovePaddle(game, input.Value!.Value / 10d); break;
                    case "axis": axis = input.Value!.Value; break;
                }
            }
            if (step < request.Steps)
            {
                // Waiting for a serve and pausing have no simulation ticks in the browser's replay.
                if (game.Status != Status.Running) return false;
                Advance(game, axis);
            }
        }
        if (game.Status != Status.GameOver) return false;
        result = new(game.Score, (long)request.Steps * StepMs, game.Level);
        return true;
    }

    private enum Status { Ready, Running, Serving, GameOver }
    private sealed class Ball(double x, double y, double vx = 0, double vy = 0)
    {
        public double X = x, Y = y, Vx = vx, Vy = vy;
    }
    private sealed class Brick(int row, int column)
    {
        public int Row = row, Column = column;
        public double X = 122 + column * 36, Y = 64 + row * 36;
        public bool Alive = true;
    }
    private sealed class Drop(string kind, double x, double y)
    {
        public string Kind = kind;
        public double X = x, Y = y, Speed = 120;
        public bool Caught;
    }
    private sealed class Game
    {
        public Status Status = Status.Ready;
        public int Level = 1, Score, Lives = 3, Remaining = 72, Destroyed;
        public int LaunchSign, DropOffset;
        public double Elapsed, BallSpeed = 310, PaddleX = 246, PaddleWidth = BaseWidth;
        public double WideUntil, MultiUntil, BlastUntil, LaunchRatio;
        public List<Brick> Bricks = MakeBricks();
        public List<Ball> Balls = [];
        public List<Drop> Drops = [];
        public Game(uint seed)
        {
            LaunchSign = (seed & 1) != 0 ? -1 : 1;
            LaunchRatio = 0.28 + (((seed >> 1) + 7) % 15) / 100d;
            DropOffset = (int)((seed >> 8) % 3);
            Balls.Add(Attached(this));
        }
    }
    private readonly record struct Contact(double Nx, double Ny, double Penetration);
    private static double Clamp(double value, double minimum, double maximum) => Math.Max(minimum, Math.Min(maximum, value));
    private static double Snap(double value) => Math.Floor(value * 1_000_000 + 0.5) / 1_000_000;
    private static double SpeedForLevel(int level) => Math.Min(760, 310 + (level - 1) * 32);
    private static List<Brick> MakeBricks()
    {
        var bricks = new List<Brick>(72);
        for (var row = 0; row < 10; row++) for (var column = 0; column < 10; column++)
            if (Logo[row][column] != '.') bricks.Add(new(row, column));
        return bricks;
    }
    private static Ball Attached(Game game) => new(game.PaddleX + game.PaddleWidth / 2, 548 - Radius - 2);
    private static void MovePaddle(Game game, double center)
    {
        if (game.Status == Status.GameOver) return;
        game.PaddleX = Clamp(center - game.PaddleWidth / 2, 0, Size - game.PaddleWidth);
        if (game.Status is Status.Ready or Status.Serving)
            foreach (var ball in game.Balls) ball.X = game.PaddleX + game.PaddleWidth / 2;
    }
    private static void Launch(Game game)
    {
        if (game.Status is not (Status.Ready or Status.Serving)) return;
        game.Status = Status.Running;
        foreach (var ball in game.Balls)
        {
            ball.Vx = game.BallSpeed * game.LaunchRatio * game.LaunchSign;
            ball.Vy = -game.BallSpeed * Math.Sqrt(1 - game.LaunchRatio * game.LaunchRatio);
        }
        game.LaunchSign *= -1;
    }
    private static void Normalize(Ball ball, double speed)
    {
        var length = double.Hypot(ball.Vx, ball.Vy);
        if (!double.IsFinite(length) || length < 0.001)
        {
            ball.Vx = speed * 0.35; ball.Vy = -speed * Math.Sqrt(1 - 0.35 * 0.35); return;
        }
        var x = ball.Vx / length;
        var y = ball.Vy / length;
        if (Math.Abs(y) < 0.22) { y = Math.Sign(y == 0 ? -1 : y) * 0.22; x = Math.Sign(x == 0 ? 1 : x) * Math.Sqrt(1 - y * y); }
        if (Math.Abs(x) < 0.08) { x = Math.Sign(x == 0 ? 1 : x) * 0.08; y = Math.Sign(y == 0 ? -1 : y) * Math.Sqrt(1 - x * x); }
        ball.Vx = x * speed; ball.Vy = y * speed;
    }
    private static Contact? Touch(Ball ball, double x, double y, double width, double height)
    {
        if (ball.X + Radius < x || ball.X - Radius > x + width || ball.Y + Radius < y || ball.Y - Radius > y + height) return null;
        var dx = ball.X - Clamp(ball.X, x, x + width);
        var dy = ball.Y - Clamp(ball.Y, y, y + height);
        var distance = double.Hypot(dx, dy);
        if (distance > Radius) return null;
        if (distance > 0.0001) return new(dx / distance, dy / distance, Radius - distance);
        var nx = -1d; var ny = 0d; var nearest = ball.X - x;
        if (x + width - ball.X < nearest) { nx = 1; ny = 0; nearest = x + width - ball.X; }
        if (ball.Y - y < nearest) { nx = 0; ny = -1; nearest = ball.Y - y; }
        if (y + height - ball.Y < nearest) { nx = 0; ny = 1; nearest = y + height - ball.Y; }
        return new(nx, ny, Radius + nearest);
    }
    private static void PowerUp(Game game, string kind)
    {
        if (game.Status != Status.Running) return;
        if (kind == "wide")
        {
            var center = game.PaddleX + game.PaddleWidth / 2;
            game.WideUntil = game.Elapsed + 12000; game.PaddleWidth = 170; MovePaddle(game, center);
        }
        else if (kind == "blast") game.BlastUntil = game.Elapsed + 8000;
        else if (kind == "multi" && game.Balls.Count > 0)
        {
            game.MultiUntil = game.Elapsed + 10000;
            var source = game.Balls[0];
            foreach (var angle in new[] { -0.38, 0.38 })
            {
                if (game.Balls.Count >= 3) break;
                var ball = new Ball(source.X, source.Y,
                    source.Vx * Math.Cos(angle) - source.Vy * Math.Sin(angle),
                    source.Vx * Math.Sin(angle) + source.Vy * Math.Cos(angle));
                Normalize(ball, game.BallSpeed); game.Balls.Add(ball);
            }
        }
    }
    private static void Destroy(Game game, Brick brick)
    {
        if (!brick.Alive) return;
        brick.Alive = false; game.Remaining--; game.Destroyed++; game.Score += 10;
        if (game.Destroyed % 6 == 0 && game.Drops.Count < 10)
            game.Drops.Add(new(DropKinds[(game.Destroyed / 6 - 1 + game.DropOffset) % 3], brick.X + 16, brick.Y + 16));
    }
    private static void Hit(Game game, Brick brick)
    {
        Destroy(game, brick);
        if (game.BlastUntil > game.Elapsed)
            foreach (var neighbor in game.Bricks)
                if (neighbor.Alive && Math.Abs(neighbor.Row - brick.Row) <= 1 && Math.Abs(neighbor.Column - brick.Column) <= 1) Destroy(game, neighbor);
    }
    private static void Wave(Game game)
    {
        game.Score += 250 * game.Level; game.Level++; game.BallSpeed = SpeedForLevel(game.Level);
        game.Bricks = MakeBricks(); game.Remaining = 72; game.Drops.Clear();
        game.Status = Status.Serving; game.Balls = [Attached(game)];
    }
    private static void LoseLife(Game game)
    {
        game.Lives = Math.Max(0, game.Lives - 1); game.Drops.Clear();
        game.WideUntil = 0; game.MultiUntil = 0; game.BlastUntil = 0;
        var center = game.PaddleX + game.PaddleWidth / 2;
        game.PaddleWidth = BaseWidth; game.PaddleX = Clamp(center - BaseWidth / 2, 0, Size - BaseWidth);
        game.Status = game.Lives > 0 ? Status.Serving : Status.GameOver;
        game.Balls = game.Lives > 0 ? [Attached(game)] : [];
    }
    private static void ExpireBoosts(Game game)
    {
        if (game.MultiUntil > 0 && game.MultiUntil <= game.Elapsed)
        {
            game.MultiUntil = 0;
            if (game.Balls.Count > 1) game.Balls.RemoveRange(1, game.Balls.Count - 1);
        }
        if (game.PaddleWidth != BaseWidth && game.WideUntil <= game.Elapsed)
        {
            var center = game.PaddleX + game.PaddleWidth / 2;
            game.PaddleWidth = BaseWidth; MovePaddle(game, center);
        }
    }
    private static void Advance(Game game, int direction)
    {
        foreach (var ball in game.Balls) Normalize(ball, game.BallSpeed);
        var seconds = StepMs / 1000d;
        var steps = (int)Math.Ceiling(seconds / Math.Min(1d / 240, 2.5 / game.BallSpeed));
        var dt = seconds / steps;
        for (var step = 0; step < steps && game.Status == Status.Running; step++)
        {
            game.Elapsed += dt * 1000; ExpireBoosts(game);
            MovePaddle(game, game.PaddleX + game.PaddleWidth / 2 + direction * 500 * dt);
            foreach (var ball in game.Balls)
            {
                ball.X += ball.Vx * dt; ball.Y += ball.Vy * dt;
                if (ball.X < Radius) { ball.X = Radius; ball.Vx = Math.Abs(ball.Vx); }
                if (ball.X > Size - Radius) { ball.X = Size - Radius; ball.Vx = -Math.Abs(ball.Vx); }
                if (ball.Y < Radius) { ball.Y = Radius; ball.Vy = Math.Abs(ball.Vy); }
                if (ball.Vy > 0 && ball.Y <= 555 && Touch(ball, game.PaddleX, 548, game.PaddleWidth, 14) is not null)
                {
                    var offset = Clamp((ball.X - game.PaddleX - game.PaddleWidth / 2) / (game.PaddleWidth / 2), -1, 1);
                    var angle = offset * 1.12;
                    var oldX = ball.Vx;
                    ball.Vx = Math.Sin(angle) * game.BallSpeed; ball.Vy = -Math.Cos(angle) * game.BallSpeed;
                    if (Math.Abs(ball.Vx) < game.BallSpeed * 0.12)
                    {
                        ball.Vx = Math.Sign(oldX == 0 ? 1 : oldX) * game.BallSpeed * 0.12;
                        ball.Vy = -Math.Sqrt(game.BallSpeed * game.BallSpeed - ball.Vx * ball.Vx);
                    }
                    ball.Y = 548 - Radius - 0.05;
                }
                foreach (var brick in game.Bricks)
                {
                    if (!brick.Alive || Touch(ball, brick.X, brick.Y, 32, 32) is not { } contact) continue;
                    ball.X += contact.Nx * (contact.Penetration + 0.05); ball.Y += contact.Ny * (contact.Penetration + 0.05);
                    var toward = ball.Vx * contact.Nx + ball.Vy * contact.Ny;
                    if (toward < 0) { ball.Vx -= 2 * toward * contact.Nx; ball.Vy -= 2 * toward * contact.Ny; }
                    Normalize(ball, game.BallSpeed); Hit(game, brick); break;
                }
            }
            game.Balls.RemoveAll(ball => ball.Y - Radius > Size);
            if (game.Remaining <= 0) { Wave(game); break; }
            if (game.Balls.Count == 0) { LoseLife(game); break; }
            foreach (var drop in game.Drops)
            {
                drop.Y += drop.Speed * dt;
                if (drop.Y + 10 >= 548 && drop.Y - 10 <= 562 && drop.X + 10 >= game.PaddleX && drop.X - 10 <= game.PaddleX + game.PaddleWidth)
                {
                    PowerUp(game, drop.Kind); drop.Caught = true;
                }
            }
            game.Drops.RemoveAll(drop => drop.Caught || drop.Y - 10 > Size);
        }
        game.Elapsed = Snap(game.Elapsed); game.PaddleX = Snap(game.PaddleX);
        foreach (var ball in game.Balls) { ball.X = Snap(ball.X); ball.Y = Snap(ball.Y); ball.Vx = Snap(ball.Vx); ball.Vy = Snap(ball.Vy); }
        foreach (var drop in game.Drops) { drop.X = Snap(drop.X); drop.Y = Snap(drop.Y); drop.Speed = Snap(drop.Speed); }
    }
}
