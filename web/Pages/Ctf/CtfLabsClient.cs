using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Pages.Ctf;

internal static class CtfLabsClient
{
    internal static async Task<T> Read<T>(HttpResponseMessage response, CancellationToken ct = default)
    {
        await Check(response, ct);
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct)
            ?? throw new HttpRequestException("LUP modtog et tomt svar.");
    }

    internal static async Task Check(HttpResponseMessage response, CancellationToken ct = default)
    {
        if (response.IsSuccessStatusCode) return;
        try
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("error", out var property)
                && property.ValueKind == JsonValueKind.String && property.GetString() is { Length: > 0 and < 240 } message)
                throw new HttpRequestException(message);
        }
        catch (JsonException) { }
        throw new HttpRequestException(response.StatusCode switch
        {
            HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound => "Adgangen til miljøet er udløbet eller mangler.",
            HttpStatusCode.RequestEntityTooLarge => "Filen er for stor. Vælg en ZIP på højst 20 MB.",
            HttpStatusCode.BadRequest => "Kontrollér de udfyldte felter.",
            _ => "Kunne ikke kontakte miljøtjenesten. Prøv igen."
        });
    }

    internal static async Task Open(HttpClient http, IJSRuntime js, string route)
    {
        await using var module = await js.InvokeAsync<IJSObjectReference>("import", "./Pages/Ctf/CtfLabs.razor.js");
        await using var tab = await module.InvokeAsync<IJSObjectReference>("newTab");
        try
        {
            using var response = await http.PostAsync("ctf/labs/" + route, null);
            var link = await Read<CtfLabLink>(response);
            if (!await tab.InvokeAsync<bool>("show", link.Url))
                throw new HttpRequestException("Tillad nye faner for LUP og prøv igen.");
        }
        catch
        {
            await tab.InvokeVoidAsync("cancel");
            throw;
        }
    }

    internal static string Error(Exception ex) =>
        ex is HttpRequestException { StatusCode: null } && ex.Message.Length < 240 ? ex.Message
            : "Handlingen blev afbrudt. Prøv igen.";
}
