using System.Net;
using Microsoft.AspNetCore.Components.Forms;

namespace Mercantec.Tech.Web.Notebooks;

public sealed partial class NotebookCoverClient
{
    internal async Task<ProjectCoverProposal> PreviewProjectAsync(Guid id, int version, CancellationToken ct)
    {
        var subject = auth.Subject;
        using var request = CreateRequest(HttpMethod.Post, $"projects/group/{id:D}/cover-preview?version={version}");
        using var response = await http.SendAsync(request, ct);
        if (!auth.IsAuthenticated || subject != auth.Subject)
            throw new NotebookCoverException("Kontoen er ændret. Genindlæs siden, og prøv igen.");
        if (!response.IsSuccessStatusCode)
        {
            throw new NotebookCoverException(response.StatusCode switch
            {
                HttpStatusCode.BadRequest => "Skriv og gem projektbeskrivelsen, før du genererer et billede.",
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound =>
                    "Du har ikke adgang til at generere et billede til dette projekt.",
                HttpStatusCode.Conflict => "Projektet eller kontoen er ændret. Genindlæs siden, og prøv igen.",
                HttpStatusCode.TooManyRequests => "Grænsen for AI-billeder er nået. Prøv igen senere, eller vælg en fil.",
                HttpStatusCode.ServiceUnavailable => "AI-billeder er ikke tilgængelige lige nu. Du kan stadig vælge en fil.",
                _ => "AI kunne ikke lave et billede. Prøv igen, eller vælg en fil."
            });
        }

        if (response.Content.Headers.ContentType?.MediaType != "image/webp")
            throw new NotebookCoverException("Forslaget kunne ikke vises. Prøv igen, eller vælg en fil.");
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        if (bytes.Length is 0 or > 12 * 1024 * 1024)
            throw new NotebookCoverException("Billedet er tomt eller for stort. Prøv igen, eller vælg en fil.");
        var source = response.Headers.TryGetValues("X-LUP-Project-GitHub", out var values) ? values.FirstOrDefault() : null;
        return new ProjectCoverProposal(bytes, source, version);
    }
}

// Reuse the normal file upload and server validation on explicit acceptance.
internal sealed class ProjectCoverProposal(byte[] bytes, string? source, int version) : IBrowserFile
{
    private readonly byte[] _bytes = bytes;
    public string Name => "projektbillede.webp";
    public DateTimeOffset LastModified { get; } = DateTimeOffset.UtcNow;
    public long Size => _bytes.Length;
    public string ContentType => "image/webp";
    internal int Version => version;
    internal string PreviewUrl { get; } = "data:image/webp;base64," + Convert.ToBase64String(bytes);
    internal string Basis => source switch
    {
        "readme" => "Projektbeskrivelse og offentlig README fra GitHub",
        "repository" => "Projektbeskrivelse og oplysninger fra det offentlige GitHub-repo",
        _ => "Kun projektbeskrivelsen"
    };

    public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Size > maxAllowedSize) throw new IOException("Billedet er for stort.");
        return new MemoryStream(_bytes, writable: false);
    }
}
