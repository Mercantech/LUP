using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mercantec.Tech.Api.Integrations.Evaluations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, AllowAnonymous, Route("api/eval/{code}")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[EnableRateLimiting(PublicEvaluations.Name)]
public sealed class EvalController(IHttpClientFactory clients) : ControllerBase
{
    private static readonly JsonSerializerOptions PublicJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    [HttpGet]
    public Task<IActionResult> Lookup(string code, CancellationToken ct) => Send(code, null, ct);

    [HttpPost("responses"), RequestSizeLimit(100 * 1024)]
    public Task<IActionResult> Submit(string code, [FromBody] EvaluationSubmission submission, CancellationToken ct)
    {
        if (submission.Answers is not { Length: > 0 } || submission.Answers.Any(a => a is null || !a.IsValid()))
            return Task.FromResult<IActionResult>(BadRequest(new { message = "Kontrollér dine svar." }));
        return Send(code, submission, ct);
    }

    private async Task<IActionResult> Send(string code, EvaluationSubmission? submission, CancellationToken ct)
    {
        if (code.Length is < 4 or > 12 || !code.All(char.IsAsciiLetterOrDigit))
            return BadRequest(new { message = "Ugyldig evalueringskode." });
        code = code.ToUpperInvariant();
        using var http = clients.CreateClient(PublicEvaluations.Name);
        if (http.BaseAddress is null) return StatusCode(503);

        try
        {
            // Rebuild every request. Never pass on headers, query strings, cookies or a LUP user.
            // A POST creates a new response, so it must only be sent once.
            using var response = submission is null
                ? await http.GetAsync($"public/evaluations/by-code/{code}", ct)
                : await http.PostAsJsonAsync($"public/evaluations/{code}/responses", submission, PublicJson, ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return NotFound(new { message = "Evaluering ikke fundet" });
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestEntityTooLarge)
                return StatusCode((int)response.StatusCode);
            if (response.Content.Headers.ContentType?.MediaType != "application/json")
                return StatusCode(502);
            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                var error = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
                var message = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var detail)
                    && detail.ValueKind == JsonValueKind.String ? detail.GetString() : "Kontrollér dine svar.";
                return BadRequest(new { message });
            }
            if (response.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.Created))
                return StatusCode(502);

            if (submission is not null)
            {
                var receipt = await response.Content.ReadFromJsonAsync<PublicEvaluations.Receipt>(ct);
                if (string.IsNullOrEmpty(receipt?.Id) || receipt.SubmittedAt == default) return StatusCode(502);
                return StatusCode((int)response.StatusCode, receipt);
            }

            var lookup = await response.Content.ReadFromJsonAsync<PublicEvaluations.Lookup>(ct);
            if (lookup?.Code != code || lookup.Status is not ("DRAFT" or "OPEN" or "CLOSED")
                || lookup.Open != (lookup.Status == "OPEN") || lookup.Open && lookup.Sections is null)
                return StatusCode(502);
            return new JsonResult(lookup.Open ? lookup : lookup with { Sections = null, Questions = null }, PublicJson);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return StatusCode(504);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            return StatusCode(502);
        }
    }
}
