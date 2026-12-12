using System.Security.Claims;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Mercantec.Tech.Api.Tests;

public sealed class SlidesControllerTests
{
    private static SlidesController Controller(ClaimsPrincipal? user = null) => new()
    {
        ControllerContext = new() { HttpContext = new DefaultHttpContext { User = user ?? new() } }
    };

    private static ClaimsPrincipal Member() => new(new ClaimsIdentity([new Claim("sub", Guid.NewGuid().ToString())], "test"));

    [Fact]
    public void Slides_require_login_including_direct_document_and_asset_links()
    {
        Assert.True(Attribute.IsDefined(typeof(SlidesController), typeof(AuthorizeAttribute)));
        var cache = Assert.Single(typeof(SlidesController).GetCustomAttributes(typeof(ResponseCacheAttribute), false).Cast<ResponseCacheAttribute>());
        Assert.True(cache.NoStore);
        Assert.Equal(ResponseCacheLocation.None, cache.Location);
        var controller = Controller();
        Assert.IsType<UnauthorizedResult>(controller.Catalog().Result);
        Assert.IsType<UnauthorizedResult>(controller.Document("sql-joins"));
        Assert.IsType<UnauthorizedResult>(controller.Asset("shared", "navigation.js"));
    }

    [Fact]
    public void Members_can_read_published_decks_and_their_previews_from_the_private_build()
    {
        var controller = Controller(Member());
        var decks = Assert.IsAssignableFrom<IReadOnlyList<SlideDeck>>(Assert.IsType<OkObjectResult>(controller.Catalog().Result).Value);
        Assert.Contains(decks, deck => deck.Slug == "sql-joins");
        foreach (var deck in decks)
        {
            var file = Assert.IsType<FileStreamResult>(controller.Document(deck.Slug));
            Assert.StartsWith("text/html", file.ContentType);
            Assert.Contains("sandbox", controller.Response.Headers.ContentSecurityPolicy.ToString());
            Assert.Equal("nosniff", controller.Response.Headers.XContentTypeOptions);
            using var reader = new StreamReader(file.FileStream);
            var html = reader.ReadToEnd();
            Assert.NotEmpty(deck.Slides);
            foreach (var slide in deck.Slides)
                Assert.Contains(slide.Id, html);
            foreach (var path in deck.Slides.Select(slide => slide.Thumbnail).Append(deck.Cover))
            {
                var preview = Assert.IsType<FileStreamResult>(controller.Asset(deck.Slug, path));
                using var image = preview.FileStream;
                Assert.StartsWith("image/", preview.ContentType);
                Assert.True(image.Length > 0);
            }
        }
        var navigation = Assert.IsType<FileStreamResult>(controller.Asset("shared", "navigation.js"));
        using var js = navigation.FileStream;
        Assert.Contains("javascript", navigation.ContentType);
        Assert.True(js.Length > 0);
        Assert.IsType<NotFoundResult>(controller.Document("shared"));
        Assert.IsType<NotFoundResult>(controller.Document("unknown"));
    }

    [Theory]
    [InlineData("unknown", "navigation.js")]
    [InlineData("sql-joins", "index.html")]
    [InlineData("sql-joins", "../shared/navigation.js")]
    [InlineData("sql-joins", "assets/../../shared/navigation.js")]
    [InlineData("sql-joins", "%2e%2e/shared/navigation.js")]
    [InlineData("sql-joins", @"..\shared\navigation.js")]
    [InlineData("sql-joins", "/shared/navigation.js")]
    [InlineData("sql-joins", "assets/missing.webp")]
    [InlineData("shared", "../catalog.json")]
    [InlineData("shared", "catalog.json")]
    [InlineData("shared", null)]
    public void Asset_routes_never_serve_other_decks_or_unknown_resources(string slug, string? path) =>
        Assert.IsType<NotFoundResult>(Controller(Member()).Asset(slug, path));
}
