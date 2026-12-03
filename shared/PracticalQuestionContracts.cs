namespace Mercantec.Tech.Contracts;

public static class PracticalQuestionLimits
{
    public const int QuestionLength = 600;
    public const int AnswerLength = 2000;
}

public sealed record PracticalQuestionDto(Guid Id, string Question, string? Answer, string? AnsweredBy);
public sealed record PracticalQuestionsDto(bool CanAnswer, PracticalQuestionDto[] Questions);
public sealed record AskPracticalQuestion(Guid Id, Guid Subject, string? Question);
public sealed record AnswerPracticalQuestion(Guid Subject, string? Answer);