using System.Security.Claims;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Characters;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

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
        Assert.IsType<UnauthorizedResult>(controller.Download("sql-joins", "final.pdf", new ConfigurationManager()));
    }

    [Theory]
    [InlineData("final.pdf", "sql-joins.pdf", "application/pdf")]
    [InlineData("steps.pdf", "sql-joins-alle-trin.pdf", "application/pdf")]
    [InlineData("final.pptx", "sql-joins.pptx", "application/vnd.openxmlformats-officedocument.presentationml.presentation")]
    [InlineData("steps.pptx", "sql-joins-alle-trin.pptx", "application/vnd.openxmlformats-officedocument.presentationml.presentation")]
    public void Downloads_are_private_attachments_for_published_decks(string file, string download, string type)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var config = new ConfigurationManager { ["Slides:ExportDirectory"] = root.FullName };
            var controller = Controller(Member());
            Assert.IsType<NotFoundResult>(controller.Download("sql-joins", file, config));
            var folder = root.CreateSubdirectory("sql-joins");
            var path = Path.Combine(folder.FullName, file);
            File.WriteAllText(path, "fixture");
            var result = Assert.IsType<PhysicalFileResult>(controller.Download("sql-joins", file, config));
            Assert.Equal(path, result.FileName);
            Assert.Equal(type, result.ContentType);
            Assert.Equal(download, result.FileDownloadName);
            Assert.Equal("nosniff", controller.Response.Headers.XContentTypeOptions);

            File.WriteAllText(Path.Combine(folder.FullName, "index.html"), "fixture");
            Assert.IsType<NotFoundResult>(controller.Download("sql-joins", "index.html", config));
            Assert.IsType<NotFoundResult>(controller.Download("sql-joins", "../sql-joins/" + file, config));
            Assert.IsType<NotFoundResult>(controller.Download("./sql-joins", file, config));
            folder.MoveTo(Path.Combine(root.FullName, "unpublished"));
            Assert.IsType<NotFoundResult>(controller.Download("unpublished", file, config));
        }
        finally { root.Delete(recursive: true); }
    }

    [Fact]
    public void Published_slide_credits_reference_distinct_character_profiles()
    {
        var catalog = Controller(Member()).Catalog();
        var decks = Assert.IsAssignableFrom<IReadOnlyList<SlideDeck>>(Assert.IsType<OkObjectResult>(catalog.Result).Value);
        foreach (var deck in decks)
        {
            Assert.Distinct(deck.CharacterSlugs);
            foreach (var slug in deck.CharacterSlugs)
                Assert.Equal(slug, CharacterCatalog.Find(slug)?.Slug);
        }

        var shared = Assert.Single(decks, deck => deck.Slug == "orm-ef-core");
        Assert.Contains("bilbo", shared.CharacterSlugs);
        Assert.Contains("raymond", shared.CharacterSlugs);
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
