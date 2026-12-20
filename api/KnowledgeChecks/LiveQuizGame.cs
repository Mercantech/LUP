using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.KnowledgeChecks;

internal sealed record LiveQuizGame(string Phase, int QuestionIndex, bool Locked, DateTimeOffset? DeadlineUtc,
    LiveQuizParticipant[] Players, LiveQuizRoundAnswer[] Answers,
    bool SpeedBonus = true, int ExtraSeconds = 0, LiveQuizRound[]? History = null)
{
    public static LiveQuizGame New(bool speedBonus) => new(LiveQuiz.Lobby, -1, false, null, [], [], speedBonus);

    public string PhaseAt(DateTimeOffset now) => Phase == LiveQuiz.Question
        && (now >= DeadlineUtc || Players.Length > 0 && Answers.Length == Players.Length)
            ? LiveQuiz.Reveal : Phase;

    public LiveQuizGame OpenQuestion(DateTimeOffset now, int seconds) => this with
    {
        Phase = LiveQuiz.Question, QuestionIndex = QuestionIndex + 1,
        DeadlineUtc = now.AddSeconds(seconds), ExtraSeconds = 0, Answers = []
    };

    public LiveQuizGame ShowLeaderboard()
    {
        // Player order is stable after the lobby. Later arrivals are appended and
        // never count as missing answers on a question they could not play.
        var answers = Answers.ToDictionary(answer => answer.PlayerId);
        var responses = Players.TakeWhile(player => player.FirstQuestionIndex <= QuestionIndex)
            .Select(player => answers.TryGetValue(player.Id, out var answer)
                ? new LiveQuizResponse(answer.SelectedOptions, answer.Text, answer.Correct, answer.Points)
                : null).ToArray();
        return this with
        {
            Phase = LiveQuiz.Leaderboard, Players = ScorePlayers(),
            History = [.. History ?? [], new(QuestionIndex, responses)]
        };
    }

    public LiveQuizGame Finish()
    {
        var scored = Phase is LiveQuiz.Question or LiveQuiz.Reveal ? ShowLeaderboard() : this;
        return scored with { Phase = LiveQuiz.Finished, Locked = true };
    }

    public LiveQuizState Project(LiveKnowledgeCheck room, KnowledgeCheckQuestion[] questions, DateTimeOffset now,
        bool isHost, LiveQuizParticipant? player = null)
    {
        var phase = PhaseAt(now);
        var showQuestion = phase is LiveQuiz.Question or LiveQuiz.Reveal;
        var question = showQuestion ? questions[QuestionIndex] : null;
        var rankings = Rankings(phase == LiveQuiz.Reveal ? ScorePlayers() : Players);
        var personal = player is null ? null : PersonalState(player.Id, phase, rankings);
        var participants = phase == LiveQuiz.Reveal
            ? Players.Count(p => p.FirstQuestionIndex <= QuestionIndex) : Players.Length;
        return new(room.Code, room.Title, phase, QuestionIndex, questions.Length, room.QuestionSeconds, now,
            phase == LiveQuiz.Question ? DeadlineUtc : null, Locked, isHost, participants, Answers.Length,
            question is null ? null : new(question.Kind, question.Prompt, question.Options),
            phase == LiveQuiz.Reveal ? Reveal(question!, Answers.Select(a => a.SelectedOptions), Answers.Count(a => a.Correct)) : null,
            isHost && phase == LiveQuiz.Lobby ? Players.Select(p => new LiveQuizPlayer(p.Id, p.Nickname)).ToArray() : [],
            phase is LiveQuiz.Leaderboard or LiveQuiz.Finished && QuestionIndex >= 0
                ? rankings.Take(isHost && phase == LiveQuiz.Finished ? rankings.Length : 5)
                    .Select(entry => new LiveQuizStanding(entry.Rank, entry.Player.Nickname, entry.Player.Score)).ToArray()
                : [],
            personal, phase == LiveQuiz.Finished ? Recap(questions, player) : null, ExtraSeconds, SpeedBonus);
    }

    public static int Points(DateTimeOffset deadline, int seconds, DateTimeOffset received) =>
        500 + (int)Math.Round(500 * Math.Clamp((deadline - received).TotalSeconds / seconds, 0, 1));

    private LiveQuizRecap[] Recap(KnowledgeCheckQuestion[] questions, LiveQuizParticipant? player)
    {
        var slot = player is null ? -1 : Array.FindIndex(Players, p => p.Id == player.Id);
        return (History ?? []).Where(round => slot < round.Responses.Length).Select(round =>
        {
            var question = questions[round.QuestionIndex];
            var submitted = round.Responses.OfType<LiveQuizResponse>().ToArray();
            var correct = submitted.Count(a => a.Correct);
            return new LiveQuizRecap(round.QuestionIndex, new(question.Kind, question.Prompt, question.Options),
                Reveal(question, submitted.Select(a => a.SelectedOptions), correct),
                round.Responses.Length, submitted.Length, correct, slot < 0 ? null : round.Responses[slot]);
        }).ToArray();
    }

    private static LiveQuizReveal Reveal(KnowledgeCheckQuestion question, IEnumerable<int[]> selections, int correct)
    {
        var counts = new int[question.Options.Length];
        foreach (var selected in selections)
            foreach (var index in selected)
                counts[index]++;
        return new(question.CorrectOptions, question.AcceptedAnswers, counts, question.Explanation,
            question.LearnMoreUrl, question.LearnMoreTitle, correct, question.OptionExplanations);
    }

    private LiveQuizPersonal PersonalState(Guid playerId, string phase,
        (LiveQuizParticipant Player, int Rank)[] rankings)
    {
        var (player, rank) = rankings.Single(entry => entry.Player.Id == playerId);
        var answer = Answers.FirstOrDefault(item => item.PlayerId == playerId);
        var joinedAfter = QuestionIndex >= 0 && player.FirstQuestionIndex > QuestionIndex;
        var showResult = phase is LiveQuiz.Reveal or LiveQuiz.Leaderboard or LiveQuiz.Finished && QuestionIndex >= 0 && !joinedAfter;
        return new(player.Nickname, player.Score, rank, answer is not null, answer?.SelectedOptions ?? [], answer?.Text,
            showResult ? answer?.Correct ?? false : null, showResult ? answer?.Points ?? 0 : null, player.Streak, joinedAfter);
    }

    private LiveQuizParticipant[] ScorePlayers()
    {
        var answers = Answers.ToDictionary(answer => answer.PlayerId);
        return Players.Select(player => answers.TryGetValue(player.Id, out var answer) && answer.Correct
            ? player with { Score = player.Score + answer.Points, Streak = player.Streak + 1 }
            : player with { Streak = 0 }).ToArray();
    }

    private static (LiveQuizParticipant Player, int Rank)[] Rankings(LiveQuizParticipant[] players)
    {
        var ordered = players.OrderByDescending(player => player.Score).ToArray();
        var rankings = new (LiveQuizParticipant Player, int Rank)[ordered.Length];
        for (var index = 0; index < ordered.Length; index++)
        {
            var rank = index > 0 && ordered[index].Score == ordered[index - 1].Score
                ? rankings[index - 1].Rank : index + 1;
            rankings[index] = (ordered[index], rank);
        }
        return rankings;
    }
}

internal sealed record LiveQuizParticipant(Guid Id, string Nickname, string TokenHash, int Score = 0, int Streak = 0,
    int FirstQuestionIndex = 0);
internal sealed record LiveQuizRound(int QuestionIndex, LiveQuizResponse?[] Responses);
internal sealed record LiveQuizRoundAnswer(Guid PlayerId, int[] SelectedOptions, string? Text, bool Correct, int Points);
