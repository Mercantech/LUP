using System.Net;
using System.Net.Http.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Characters;

namespace Mercantec.Tech.Web.Tests;

internal sealed class CharacterQuizTestApi(
    string? characterSlug = null, KnowledgeCheckCharacterSummary[]? quizzes = null, SlideDeck[]? decks = null) : HttpMessageHandler
{
    private const string Prefix = "/api/knowledge-checks/characters/";
    public int SlideRequests { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = request.RequestUri?.AbsolutePath;
        if (request.Method == HttpMethod.Get && path == "/api/slides")
        {
            SlideRequests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(decks ?? []) });
        }
        if (request.Method == HttpMethod.Get && decks?.Any(d => path == $"/api/slides/{d.Slug}/files/{d.Cover}") == true)
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent([1]) { Headers = { ContentType = new("image/webp") } }
            });
        if (request.Method == HttpMethod.Get && path == "/api/character-artwork")
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new CharacterGeneratedArtPage([], null))
            });
        if (request.Method != HttpMethod.Get || path is null || !path.StartsWith(Prefix, StringComparison.Ordinal)
            || CharacterCatalog.Find(path[Prefix.Length..]) is null)
            throw new InvalidOperationException($"Unexpected character profile request: {request.Method} {request.RequestUri}");

        KnowledgeCheckCharacterSummary[] items = path == Prefix + characterSlug ? quizzes ?? [] : [];
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(items) });
    }
}
