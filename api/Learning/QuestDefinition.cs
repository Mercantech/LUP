using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Learning;

internal static class QuestDefinition
{
    internal static bool IsValid(string? title, string? description, string submissionMode, string kind) =>
        !string.IsNullOrWhiteSpace(title) && title.Length <= 200 && description is not null && description.Length <= 20000
        && submissionMode is "individual" or "group" or "either" && kind is "main" or "daily" or "side";

    internal static LearningQuest Create(SaveQuest request, string audienceMode = "hold") => new()
    {
        Id = Guid.NewGuid(),
        HoldId = request.HoldId,
        Title = request.Title.Trim(),
        Description = request.Description,
        SubmissionMode = request.SubmissionMode,
        Published = request.Published,
        DeadlineUtc = request.DeadlineUtc?.ToUniversalTime(),
        Kind = request.Kind,
        GroupSetId = request.GroupSetId,
        Required = request.Required,
        AudienceMode = audienceMode,
        CreatedAtUtc = DateTimeOffset.UtcNow
    };
}
