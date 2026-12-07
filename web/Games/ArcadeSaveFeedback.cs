namespace Mercantec.Tech.Web.Games;

public sealed record ArcadeSaveFeedback(bool Saved, int Score, long DurationMs, int Level, int? Rank, bool NewBest, bool NeedsProfileName, string Message);
public sealed record ArcadeProfileFeedback(bool Saved, string Message);
