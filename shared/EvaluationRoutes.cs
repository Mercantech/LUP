namespace Mercantec.Tech.Contracts;

// Keep the Blazor bridge and the API limited to the same teacher operations.
public static class EvaluationRoutes
{
    public static bool IsTeacherPage(string? path) => path?.Split('/') switch
    {
        [""] or ["templates"] => true,
        ["templates", var id] => IsId(id),
        ["evaluations", var id] => IsId(id) ||
            id.StartsWith("new?templateId=", StringComparison.Ordinal) && IsId(id["new?templateId=".Length..]),
        ["evaluations", var id, "present" or "results"] => IsId(id),
        ["evaluations", var id, "results", "slideshow"] => IsId(id),
        _ => false
    };

    public static bool IsTeacherEndpoint(string? verb, string? path) => path?.Split('/') switch
    {
        ["", "evaluations" or "templates"] => verb is "GET" or "POST",
        ["", "evaluations", var id] => IsId(id) && verb is "GET" or "PATCH" or "DELETE",
        ["", "evaluations", var id, "status"] => IsId(id) && verb == "PATCH",
        ["", "evaluations", var id, "structure"] => IsId(id) && verb == "PUT",
        ["", "evaluations", var id, "results", "summary" or "responses"] => IsId(id) && verb == "GET",
        ["", "evaluations", var id, "ai", "texts" or "report" or "builder-chat"] => IsId(id) && verb == "POST",
        ["", "templates", var id] => IsId(id) && verb is "GET" or "PUT" or "DELETE",
        ["", "templates", "from-evaluation", var id] => IsId(id) && verb == "POST",
        _ => false
    };

    private static bool IsId(string id) =>
        id.Length is > 0 and <= 128 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
