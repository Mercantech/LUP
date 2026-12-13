using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Integrations.Samspil;

public sealed class SamspilClient(HttpClient http)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    // Only the deployment may set the trusted destination of the Mercantec bearer.
    internal static void Configure(HttpClient client, string? origin)
    {
        if (Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
            uri.IsWellFormedOriginalString() && uri.UserInfo.Length == 0 && uri.PathAndQuery == "/" && uri.Fragment.Length == 0)
            client.BaseAddress = uri;
        client.Timeout = TimeSpan.FromSeconds(6);
        client.MaxResponseContentBufferSize = 4096;
    }

    public async Task<SamspilResult?> GetAsync(AuthenticationHeaderValue bearer, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/me/profile-summary");
        var summary = await SendAsync<Summary>(request, bearer, ct);
        if (summary.Result is { } result &&
            (!SamspilResult.IsValidCode(result.Code) || result.Length is < 30 or > 150 || result.CreatedAt == default))
            throw new JsonException("Invalid Samspil summary.");
        return summary.Result;
    }

    public async Task<SamspilAttempt> ReadAttemptAsync(Guid subject, AuthenticationHeaderValue bearer, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/me/result");
        var envelope = await SendAsync<AttemptResponse>(request, bearer, ct);
        return envelope.Result is { } result ? ToAttempt(subject, result) : new(subject, null, [], []);
    }

    public async Task<SamspilAttempt> SaveAttemptAsync(Guid subject, string name, SamspilSubmission submission,
        AuthenticationHeaderValue bearer, CancellationToken ct)
    {
        var scores = SamspilTest.Score(submission.Answers);
        var id = ResultId(subject, submission);
        // Samspil stores all question slots. Only the answered prefix leaves LUP's API for the UI.
        var answers = new int?[SamspilTest.Questions.Count];
        for (var i = 0; i < submission.Answers.Length; i++) answers[i] = submission.Answers[i];
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/me/result")
        {
            Content = JsonContent.Create(new
            {
                id, name, instrument = SamspilTest.Instrument, answers, scores,
                code = SamspilTest.Code(scores), length = submission.Answers.Length,
                balanced = scores.Take(4).Any(s => Math.Abs(s - 50) < 10),
                createdAt = DateTimeOffset.UtcNow
            })
        };
        var envelope = await SendAsync<AttemptResponse>(request, bearer, ct);
        if (envelope.Result?.Id != id) throw new JsonException("Unconfirmed Samspil save.");
        var saved = ToAttempt(subject, envelope.Result);
        if (!saved.Answers.SequenceEqual(submission.Answers)) throw new JsonException("Mismatched Samspil answers.");
        return saved;
    }

    // Samspil upserts by UUID. Scope the retry key to this account and payload so a client
    // can never select an existing result to overwrite, even when reusing an old submission ID.
    private static Guid ResultId(Guid subject, SamspilSubmission submission)
    {
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { source = "lup", subject, submission }, JsonOptions));
        hash[6] = (byte)((hash[6] & 0x0f) | 0x80);
        hash[8] = (byte)((hash[8] & 0x3f) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }

    private static SamspilAttempt ToAttempt(Guid subject, RemoteResult result)
    {
        if (result.Instrument != SamspilTest.Instrument || result.CreatedAt == default ||
            result.Length < SamspilTest.Minimum || result.Length > SamspilTest.Questions.Count ||
            result.Answers is null || result.Answers.Length < result.Length || result.Answers.Length > SamspilTest.Questions.Count)
            throw new JsonException("Invalid Samspil attempt.");
        var answers = result.Answers.Take(result.Length).Select(a => a ?? throw new JsonException("Missing Samspil answer.")).ToArray();
        if (!SamspilTest.ValidAnswers(answers)) throw new JsonException("Invalid Samspil answers.");
        var scores = SamspilTest.Score(answers);
        if (result.Code != SamspilTest.Code(scores) || result.Scores is null || !scores.SequenceEqual(result.Scores))
            throw new JsonException("Invalid Samspil scores.");
        return new(subject, new(result.Code, result.Length, result.CreatedAt), answers, scores);
    }

    private async Task<T> SendAsync<T>(HttpRequestMessage request, AuthenticationHeaderValue bearer, CancellationToken ct)
    {
        if (http.BaseAddress is null) throw new HttpRequestException("Samspil origin unavailable.");
        request.Headers.Authorization = bearer;
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return JsonSerializer.Deserialize<T>(await response.Content.ReadAsByteArrayAsync(ct), JsonOptions)
            ?? throw new JsonException("Empty Samspil response.");
    }

    private sealed record Summary([property: JsonRequired] SamspilResult? Result);
    private sealed record AttemptResponse([property: JsonRequired] RemoteResult? Result);
    private sealed record RemoteResult(Guid Id, string Instrument, string Code, int Length, DateTimeOffset CreatedAt,
        int?[] Answers, int[] Scores);
}
