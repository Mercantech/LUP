using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Mercantec.Tech.Web.Pages.Ctf;

internal static class CtfRequest
{
    internal static async Task<T> Read<T>(HttpClient http, string path, CancellationToken token,
        object? body = null, HttpMethod? verb = null) where T : class
    {
        using var request = new HttpRequestMessage(verb ?? HttpMethod.Get, $"ctf/{path}");
        if (body != null) request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request, token);
        if (!response.IsSuccessStatusCode)
        {
            string? detail = null;
            if (response.Content.Headers.ContentType?.MediaType == "application/json")
            {
                try
                {
                    using var data = await response.Content.ReadFromJsonAsync<JsonDocument>(token);
                    if (data?.RootElement.ValueKind == JsonValueKind.Object &&
                        data.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
                        detail = error.GetString();
                }
                catch (JsonException) { }
            }
            throw new CtfMessage(detail ?? response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Din session er udløbet. Log ind igen.",
                HttpStatusCode.Forbidden => "Du har ikke adgang til denne handling.",
                HttpStatusCode.NotFound => "Denne del af CTF er ikke tilgængelig.",
                HttpStatusCode.TooManyRequests => "Vent et øjeblik, før du indsender flere flag.",
                _ => "LUP kunne ikke gennemføre handlingen. Prøv igen."
            });
        }
        return await response.Content.ReadFromJsonAsync<T>(token) ?? throw new CtfMessage("LUP returnerede et tomt svar.");
    }

    internal static string Error(Exception e) => e is CtfMessage ? e.Message : "Der er ikke forbindelse til CTF. Prøv igen.";
    internal static string Time(DateTime date) => date.ToLocalTime().ToString("dd.MM.yyyy 'kl.' HH.mm");
}

internal sealed class CtfMessage(string message) : Exception(message);
