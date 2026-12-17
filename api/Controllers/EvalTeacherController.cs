using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Integrations.Evaluations;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/teacher/eval")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class EvalTeacherController(IHttpClientFactory clients) : ControllerBase
{
    [Route("{**path}"), AcceptVerbs("GET", "POST", "PUT", "PATCH", "DELETE")]
    [RequestSizeLimit(100 * 1024)]
    public async Task<IActionResult> Send([FromRoute] string path,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body, CancellationToken ct)
    {
        if (!UserClaims.IsTeacher(User) || UserClaims.GetSub(User) is not Guid sub || sub == Guid.Empty)
            return Forbid();
        if (!AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var bearer)
            || !bearer.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(bearer.Parameter))
            return Unauthorized();
        if (Request.QueryString.HasValue || !EvaluationRoutes.IsTeacherEndpoint(Request.Method, "/" + path))
            return NotFound();
        if (Request.Method is "POST" or "PUT" or "PATCH" ? body?.ValueKind != JsonValueKind.Object : body.HasValue)
            return BadRequest();

        using var http = clients.CreateClient(EvaluationClients.Teacher);
        if (http.BaseAddress is null) return StatusCode(503);

        // The evaluation service validates the same token and checks ownership. Never copy other
        // request headers or upstream headers (including cookies and redirect destinations).
        using var request = new HttpRequestMessage(new HttpMethod(Request.Method), path);
        request.Headers.Authorization = bearer;
        if (body.HasValue) request.Content = new StringContent(body.Value.GetRawText(), Encoding.UTF8, "application/json");
        try
        {
            using var response = await http.SendAsync(request, ct);
            var status = (int)response.StatusCode;
            if (status is 204 or 401 or 403 or 413 or 429 or 503) return StatusCode(status);
            if (status is not (200 or 201 or 400 or 404 or 409 or 422)
                || response.Content.Headers.ContentType?.MediaType != "application/json")
                return StatusCode(502);
            var result = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            return new JsonResult(result) { StatusCode = status };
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
