using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Olc;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class OlcControlTests
{
    private async Task<OlcMessageEmoji[]> MessageEmojis() =>
        Assert.IsType<OlcMessageEmoji[]>(Assert.IsType<JsonResult>(
            await Screen(cookie: Unlock()).MessageEmojis(new OlcDisplayStore(db, clock), default)).Value);

    [Fact]
    public async Task MessageEmojisRequireScreenAccessAndAnActiveMessage()
    {
        var store = new OlcDisplayStore(db, clock);
        foreach (var screen in new[] { Screen(), Screen("changed", Unlock()) })
            Assert.Equal(403, Assert.IsType<StatusCodeResult>(
                await screen.MessageEmojis(store, new CancellationToken(canceled: true))).StatusCode);

        Assert.Empty(await MessageEmojis());
        var saved = await Publish(OlcDisplaySettings.Default with
        {
            Message = "Hej 👋 :lupp_wave:", MessageUntil = clock.Now.AddMinutes(5)
        });
        Assert.Equal("lupp_wave", Assert.Single(await MessageEmojis()).Name);
        clock.Now = saved.MessageUntil!.Value;
        Assert.Empty(await MessageEmojis());
    }

    [Fact]
    public async Task ImageTicketDoesNotOutliveScheduledMessage()
    {
        clock.Now = DateTimeOffset.UtcNow;
        var end = clock.Now.AddMinutes(10);
        db.CustomEmojis.Add(new CustomEmoji { Id = Guid.NewGuid(), Name = "kat", Key = "emojis/kat" });
        await db.SaveChangesAsync();
        await Publish(OlcDisplaySettings.Default with { Message = ":kat:", MessageUntil = end });
        var item = Assert.Single(await MessageEmojis());
        var ticket = Ticket(item);
        using var payload = JsonDocument.Parse(protection.CreateProtector("Mercantec.CustomEmoji.v1").Unprotect(ticket));
        Assert.Equal(end, payload.RootElement.GetProperty("ExpiresAtUtc").GetDateTimeOffset());
    }

    private static string Ticket(OlcMessageEmoji item) =>
        QueryHelpers.ParseQuery(new Uri("https://lup.test" + item.ContentUrl).Query)["ticket"].ToString();

    [Fact]
    public async Task OnlyReferencedImagesAreSharedAndEachTicketOpensOnlyItsOwnImage()
    {
        var upload = new CustomEmoji
        {
            Id = Guid.NewGuid(), Name = "olc-kat", Key = "emojis/kat", ContentType = "image/png", AltText = "Kat på bordet"
        };
        var smile = new CustomEmoji
        {
            Id = Guid.NewGuid(), Name = "smile", Key = "standard-emojis/1f604.png", ContentType = "image/png"
        };
        db.CustomEmojis.AddRange(upload, smile,
            new CustomEmoji { Id = Guid.NewGuid(), Name = "hidden", Key = "emojis/hidden" });
        await db.SaveChangesAsync();
        await Publish(OlcDisplaySettings.Default with
        {
            Message = "Hej 👋 :olc-kat: :OLC-KAT: :smile: :LUPP_WAVE: :ukendt: ord:hidden:"
        });

        var items = await MessageEmojis();
        Assert.Equal(3, items.Length);
        var lupp = CharacterEmojiCatalog.All.Single(e => e.Name == "lupp_wave");
        Assert.Contains(new OlcMessageEmoji(lupp.Id, lupp.Name, lupp.Preview, lupp.Alt), items);
        Assert.Equal(upload.AltText, Assert.Single(items, e => e.Name == upload.Name).AltText);

        var storage = new EmojisControllerTests.FakeEmojiStorage();
        storage.Objects[upload.Key] = ([1, 2, 3], upload.ContentType);
        var anonymous = new EmojisController(db, storage, protection)
            { ControllerContext = new() { HttpContext = new DefaultHttpContext() } };
        Assert.IsType<UnauthorizedResult>(await anonymous.List(default));
        foreach (var row in new[] { upload, smile })
        {
            var item = Assert.Single(items, e => e.Id == row.Id);
            Assert.StartsWith($"/api/emojis/{row.Id}/content?ticket=", item.ContentUrl);
            var ticket = Ticket(item);
            var other = row == upload ? smile : upload;
            Assert.IsType<UnauthorizedResult>(await anonymous.Content(other.Id, default, ticket));
            var file = Assert.IsType<FileStreamResult>(await anonymous.Content(row.Id, default, ticket));
            await using var image = file.FileStream;
            Assert.True(image.Length > 0);
        }
    }

    [Fact]
    public async Task LegacyUploadsKeepTheirNamesAndUnrelatedIdCollisionsAreNeverShared()
    {
        var nameCollision = new CustomEmoji { Id = Guid.NewGuid(), Name = "raymond_wave", Key = "emojis/old" };
        var id = CharacterEmojiCatalog.All.Single(e => e.Name == "raymond_help").Id;
        db.CustomEmojis.AddRange(nameCollision, new CustomEmoji { Id = id, Name = "unrelated", Key = "emojis/private" });
        await db.SaveChangesAsync();
        await Publish(OlcDisplaySettings.Default with { Message = ":raymond_wave: :raymond_help:" });
        Assert.Equal(nameCollision.Id, Assert.Single(await MessageEmojis()).Id);
    }
}
