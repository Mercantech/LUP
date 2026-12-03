using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext
{
    public DbSet<PracticalQuestion> PracticalQuestions => Set<PracticalQuestion>();

    private static void ConfigurePracticalQuestions(ModelBuilder model)
    {
        model.Entity<PracticalQuestion>(question =>
        {
            question.ToTable("practical_questions");
            question.HasIndex(x => x.CreatedAt);
            question.Property(x => x.Question).HasMaxLength(Contracts.PracticalQuestionLimits.QuestionLength);
            question.Property(x => x.Answer).HasMaxLength(Contracts.PracticalQuestionLimits.AnswerLength);
            question.Property(x => x.AnsweredBy).HasMaxLength(200);
        });
    }
}

public sealed class PracticalQuestion
{
    public Guid Id { get; set; }
    public Guid AuthorSub { get; set; }
    public DateTime CreatedAt { get; set; }
    public required string Question { get; set; }
    public string? Answer { get; set; }
    public string? AnsweredBy { get; set; }
}