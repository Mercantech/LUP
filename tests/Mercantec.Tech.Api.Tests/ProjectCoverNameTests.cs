using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Tests;

public sealed class ProjectCoverNameTests
{
    [Fact]
    public void Every_generated_name_has_its_own_cover_and_the_same_public_cover()
    {
        var covers = new HashSet<(int Scene, int Mascot)>();
        void Check(string name, int scene, int mascot)
        {
            var cover = ProjectNames.Cover(name);
            Assert.NotNull(cover);
            Assert.Equal((scene, mascot), cover);
            Assert.True(covers.Add(cover.Value), name);
            var repository = ProjectNames.Repository("C# og fysik", name, Guid.Empty);
            Assert.Equal(cover, ProjectNames.PublicCover(repository));
        }

        // The empty seed steps through the original word lists in order.
        for (var i = 0; i < 1024; i++)
            Check(ProjectNames.Group(Guid.Empty, i), i % 32, (i + i / 32) % 32);
        for (var i = 0; i < RouletteNameCatalog.Starts.Count; i++)
            for (var j = 0; j < RouletteNameCatalog.Ends.Count; j++)
                Check(RouletteNameCatalog.Starts[i] + RouletteNameCatalog.Ends[j], 32 + i, 32 + j);
        Assert.Equal(1600, covers.Count);
    }

    [Theory]
    [InlineData("  Hold A   FLØJLSBLØDE    VASKEBJØRNE    2  ", 18, 20)]
    [InlineData("Raske oddere 18", 0, 0)]
    [InlineData("  måneKODEKNÆKKERNE  ", 42, 51)]
    [InlineData("Stjernehold 0000f", 47, 44)]
    public void Spacing_case_prefixes_repeats_and_roulette_fallback_are_stable(string name, int scene, int mascot)
    {
        Assert.Equal((scene, mascot), ProjectNames.Cover(name));
        Assert.Equal((scene, mascot), ProjectNames.PublicCover(ProjectNames.Repository("IT", name, Guid.Empty)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("Oddere")]
    [InlineData("Nye oddere")]
    [InlineData("Raske løbere")]
    [InlineData("Raske oddere 1")]
    [InlineData("Raske oddere 02")]
    [InlineData("Raske oddere på tur")]
    [InlineData("NeonPingvinerneX")]
    [InlineData("Stjernehold 0000g")]
    [InlineData("fag-raske-oddere-9f31c4aa")]
    public void Custom_names_do_not_match_partial_words_or_slugs(string? name) =>
        Assert.Null(ProjectNames.Cover(name));

    [Theory]
    [InlineData(null)]
    [InlineData("raske-oddere-9f31c4aa")]
    [InlineData("fag-raske-oddere")]
    [InlineData("fag-raske-oddere-9f31c4ag")]
    [InlineData("fag-raske-oddere-9f31c4a")]
    [InlineData("fag--raske-oddere-9f31c4aa")]
    [InlineData("owner/fag-raske-oddere-9f31c4aa")]
    [InlineData("fag-oddere-9f31c4aa")]
    public void Public_covers_require_a_recognizable_repository_name(string? name) =>
        Assert.Null(ProjectNames.PublicCover(name));
}
