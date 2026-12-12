using Mercantec.Tech.Contracts;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Pages.Slides;

public sealed class SlideAssetReader(HttpClient http, string slug, CancellationToken token)
{
    [JSInvokable]
    public Task<byte[]> ReadAsset(bool shared, string path)
    {
        if (!SlideDeck.IsAssetPath(path))
            throw new ArgumentException("Ugyldig filsti.");
        var folder = shared ? "shared" : slug;
        return http.GetByteArrayAsync($"slides/{folder}/files/{path}", token);
    }
}
