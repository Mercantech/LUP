using System.Text.Json;

namespace Mercantec.Tech.Web.Components;

public sealed record SamspilSoftwareCase(string Focus, string Reason, string Example, string Pitfall, string Practice, string Cv, string Alt)
{
    private static readonly Dictionary<string, SamspilSoftwareCase> Cases = Load();
    public static SamspilSoftwareCase For(string code) => Cases[code];

    public static string CvFor(string code) => Cases.TryGetValue(code, out var item) ? item.Cv :
        "Når jeg udvikler software, veksler jeg mellem at afprøve en løsning selv og at gennemgå den med en makker. Vi aftaler, hvordan vi kan se, om den virker.";

    private static Dictionary<string, SamspilSoftwareCase> Load()
    {
        using var stream = typeof(SamspilSoftwareCase).Assembly.GetManifestResourceStream("SamspilSoftware.json")!;
        using var data = JsonDocument.Parse(stream);
        return data.RootElement.EnumerateObject().ToDictionary(item => item.Name, item =>
        {
            var fields = item.Value;
            return new SamspilSoftwareCase(fields.GetProperty("focus").GetString()!, fields.GetProperty("reason").GetString()!,
                fields.GetProperty("example").GetString()!, fields.GetProperty("pitfall").GetString()!,
                fields.GetProperty("practice").GetString()!, fields.GetProperty("cv").GetString()!, fields.GetProperty("alt").GetString()!);
        });
    }
}
