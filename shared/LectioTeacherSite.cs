namespace Mercantec.Tech.Contracts;

// Supplied only with authorised teacher responses. The student app has no fallback host.
public static class LectioTeacherSite
{
    public const string Header = "X-LUP-Lectio-Site";

    public static string? Read(HttpResponseMessage response) =>
        response.Headers.TryGetValues(Header, out var values)
            ? Origin(values.FirstOrDefault()) : null;

    public static string? Origin(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var site)
        && site.Scheme == Uri.UriSchemeHttps && site.UserInfo.Length == 0
            ? site.GetLeftPart(UriPartial.Authority)
            : null;
}
