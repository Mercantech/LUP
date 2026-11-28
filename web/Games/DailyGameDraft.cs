using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Games;

internal static class DailyGameDraft
{
    private static string Slot(string game, string subject) => $"lup.daily-draft.{game}.{subject}";
    private static string Prefix(DateOnly date, int version) => $"{date:yyyy-MM-dd}/{version}/";

    public static string? Read(IJSRuntime js, string game, string subject, DateOnly date, int version)
    {
        if (js is not IJSInProcessRuntime browser) return null;
        try
        {
            var saved = browser.Invoke<string?>("sessionStorage.getItem", Slot(game, subject));
            var prefix = Prefix(date, version);
            return saved?.StartsWith(prefix, StringComparison.Ordinal) == true ? saved[prefix.Length..] : null;
        }
        catch (JSException) { return null; }
    }

    public static void Write(IJSRuntime js, string game, string subject, DateOnly date, int version, string? text)
    {
        if (js is not IJSInProcessRuntime browser) return;
        try
        {
            var key = Slot(game, subject);
            if (string.IsNullOrEmpty(text))
                browser.InvokeVoid("sessionStorage.removeItem", key);
            else
                browser.InvokeVoid("sessionStorage.setItem", key, Prefix(date, version) + text);
        }
        catch (JSException) { /* The draft remains editable when the browser disables storage. */ }
    }
}
