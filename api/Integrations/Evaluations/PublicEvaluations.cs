using System.Text.Json.Serialization;
using Microsoft.AspNetCore.RateLimiting;

namespace Mercantec.Tech.Api.Integrations.Evaluations;

internal static class PublicEvaluations
{
    internal const string Name = "public-evaluations";

    internal static void AddPublicEvaluations(this IServiceCollection services, string? apiUrl)
    {
        services.AddHttpClient(Name, http =>
        {
            if (Uri.TryCreate(apiUrl?.TrimEnd('/') + "/", UriKind.Absolute, out var url)
                && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp && url.IsLoopback)
                && url.UserInfo.Length == 0 && url.Query.Length == 0 && url.Fragment.Length == 0)
                http.BaseAddress = url;
            http.Timeout = TimeSpan.FromSeconds(15);
            http.MaxResponseContentBufferSize = 2 * 1024 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            // Neither the browser's trace context nor baggage may accompany an anonymous response.
            ActivityHeadersPropagator = null
        }).RemoveAllLoggers();

        // Accommodate a whole class joining together without tracking individual IPs or accounts.
        services.AddRateLimiter(options => options.AddTokenBucketLimiter(Name, limiter =>
        {
            limiter.TokenLimit = 480;
            limiter.TokensPerPeriod = 120;
            limiter.ReplenishmentPeriod = TimeSpan.FromSeconds(10);
        }));
    }

    // Whitelist the public contract, including branching rules. Never return private metadata
    // if the upstream application adds fields to its responses.
    internal sealed record Lookup(bool Open, string Status, string Id, string Title, string ClassLabel,
        string Code, Section[]? Sections, Question[]? Questions);
    internal sealed record Section(string Id, string Title, int Order, string StableKey,
        Condition? ShowWhen, Question[] Questions);
    internal sealed record Question(string Id, string Type, string Text,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] int? ScaleMin,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] int? ScaleMax,
        string[] ScaleLabels, string[] MatrixItems, string[] ChoiceOptions, int Order, bool Required,
        string StableKey, Condition? ShowWhen, string SectionId);
    internal sealed record Condition(string? SourceKey, string? Op, int[]? ChoiceIndexes, int? ScaleValue,
        int? MatrixItemIndex, Condition[]? AnyOf);
    internal sealed record Receipt(string Id, DateTimeOffset SubmittedAt);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EvaluationSubmission(EvaluationAnswer[] Answers);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EvaluationAnswer(string QuestionId, int? ScaleValue, string? TextValue,
    int? MatrixItemIndex, int[]? ChoiceIndexes)
{
    internal bool IsValid() => !string.IsNullOrWhiteSpace(QuestionId) && QuestionId.Length <= 128 &&
        (ScaleValue, TextValue, ChoiceIndexes, MatrixItemIndex) switch
        {
            (>= 0, null, null, null or >= 0) => true,
            (null, not null, null, null) => true,
            (null, null, { } indexes, null) => indexes.All(i => i >= 0),
            _ => false
        };
}
