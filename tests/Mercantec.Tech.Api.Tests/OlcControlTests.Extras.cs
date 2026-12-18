using Mercantec.Tech.Api.Data.Migrations;
using Mercantec.Tech.Api.Olc;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class OlcControlTests
{
    private async Task<OlcDisplaySettings> Publish(OlcDisplaySettings settings) =>
        Assert.IsType<OlcDisplaySettings>(Assert.IsType<OkObjectResult>(await Control().Put(settings, default)).Value);

    private async Task<OlcDisplaySettings> DisplaySettings() =>
        Assert.IsType<OlcDisplaySettings>(Assert.IsType<JsonResult>(
            await Screen(cookie: Unlock()).Settings(new OlcDisplayStore(db, clock), default)).Value);

    [Fact]
    public async Task Music_requires_teacher_access_valid_volume_and_direct_audio()
    {
        var target = Guid.NewGuid();
        var audio = new OlcRoomAudio(target, true, 24, "https://radio.example.org/stream");
        var settings = OlcDisplaySettings.Default with { Extras = new(Audio: audio) };
        Assert.IsType<ForbidResult>(await Control("Elev").Put(settings, default));
        foreach (var invalid in new[] {
            audio with { ScreenId = Guid.Empty }, audio with { Volume = 0 }, audio with { Volume = 101 },
            audio with { StreamUrl = "http://radio.example.org/stream" },
            audio with { StreamUrl = "https://open.spotify.com/playlist/abc" },
            audio with { StreamUrl = "https://user:pass@radio.example.org/stream" },
            audio with { StreamUrl = "https://127.0.0.1/stream" },
            audio with { StreamUrl = "https://radio.example.org/stream?secret=value" }
        })
            Assert.IsType<BadRequestObjectResult>(await Control().Put(settings with { Extras = new(Audio: invalid) }, default));

        var saved = await Publish(settings);
        Assert.Equal(audio, (await DisplaySettings()).Extras?.Audio);
        var off = await Publish(saved with { Extras = new(Audio: audio with { Enabled = false }) });
        Assert.Equal(audio.StreamUrl, off.Extras?.Audio?.StreamUrl);
        Assert.Null((await DisplaySettings()).Extras?.Audio);
        Assert.IsType<ConflictObjectResult>(await Control().Put(saved, default));
        var local = new OlcRoomAudio(target, true);
        await Publish(off with { Extras = new(Audio: local) });
        Assert.Equal(local, (await DisplaySettings()).Extras?.Audio);
    }

    [Fact]
    public void ExtrasMigrationLeavesAllExistingDisplayAndLayoutFieldsAlone()
    {
        var migration = new OlcPanelExtras();
        var column = Assert.IsType<AddColumnOperation>(Assert.Single(migration.UpOperations));
        Assert.Equal("olc_display", column.Table);
        Assert.Equal("ExtrasJson", column.Name);
        Assert.Equal("jsonb", column.ColumnType);
        Assert.True(column.IsNullable);
        Assert.Equal(column.Name, Assert.IsType<DropColumnOperation>(Assert.Single(migration.DownOperations)).Name);
    }

    [Fact]
    public async Task EachExtraCanFillTheScreenWithoutAnExplicitLayout()
    {
        var settings = OlcDisplaySettings.Default with
        {
            ShowSchedule = false, ShowTeachers = false, ShowDeployments = false
        };
        Assert.IsType<BadRequestObjectResult>(await Control().Put(settings with { Extras = new() }, default));
        foreach (var extra in new[]
        {
            new OlcExtras(ShowNext: true), new(ShowTimer: true), new(ShowQr: true), new(ShowTip: true)
        })
        {
            settings = await Publish(settings with { Extras = extra });
            Assert.Equal(settings, await DisplaySettings());
            Assert.Null(settings.Layout);
            Assert.Equal(extra, settings.Extras);
        }
    }

    [Fact]
    public async Task Message_position_and_scale_round_trip_but_a_timed_message_cannot_leave_the_screen_blank()
    {
        var settings = OlcDisplaySettings.Default with
        {
            Message = "Vi ses 👋", ShowSchedule = false, ShowTeachers = false, ShowDeployments = false,
            Extras = new(MessageScale: 75)
        };
        var layout = OlcLayout.Resolve(settings) with { Message = new(1, 8, 10, 2) };
        settings = settings with { Layout = layout };
        foreach (var invalid in new[]
        {
            settings with { MessageUntil = clock.Now.AddHours(1) },
            settings with { Extras = new(MessageScale: 49) },
            settings with { Extras = new(MessageScale: 101) },
            settings with { Layout = layout with { Message = new(0, 0, 5, 1) } },
            settings with { ShowTeachers = true }
        })
            Assert.IsType<BadRequestObjectResult>(await Control().Put(invalid, default));
        var saved = await Publish(settings);
        Assert.Equal(settings with { Revision = 1 }, saved);
        Assert.Equal(saved, await DisplaySettings());
    }

    [Fact]
    public async Task AllSevenCardsPersistAndOverlapsAreRejected()
    {
        var settings = OlcDisplaySettings.Default with { Extras = new(true, true, true, true) };
        var layout = OlcLayout.Resolve(settings);
        var overlap = layout with { Qr = layout.Tip };
        Assert.IsType<BadRequestObjectResult>(await Control().Put(settings with { Layout = overlap }, default));
        var saved = await Publish(settings with { Layout = layout });
        Assert.Equal(settings with { Layout = layout, Revision = 1 }, saved);
        Assert.Equal(saved, await DisplaySettings());
    }

    [Fact]
    public async Task OnlyTheTeacherCanReadHiddenLabelsAndLinks()
    {
        var extras = new OlcExtras(ShowTip: true, QrTitle: "Næste øvelse", QrUrl: "https://example.org/lesson",
            TimerTitle: "Prøve", TimerMinutes: 45);
        var saved = await Publish(OlcDisplaySettings.Default with { Extras = extras });
        Assert.Equal(saved, Assert.IsType<OkObjectResult>(await Control().Get(default)).Value);
        Assert.Equal(saved with { Extras = new(ShowTip: true) }, await DisplaySettings());
        var visible = await Publish(saved with { Extras = extras with { ShowQr = true, ShowTimer = true } });
        Assert.Equal(visible, await DisplaySettings());
    }

    [Fact]
    public async Task TimerUsesTheServerClockAcrossPauseResumeAndUnrelatedChanges()
    {
        var settings = OlcDisplaySettings.Default;
        var extras = new OlcExtras(ShowTimer: true, TimerMinutes: 2);
        var deadline = clock.Now.AddMinutes(2);
        var start = settings with { Extras = extras with { TimerAction = "start", TimerEnd = clock.Now.AddDays(1) } };
        settings = await Publish(start);
        Assert.Equal(extras with { TimerEnd = deadline }, settings.Extras);
        Assert.Equal(settings, Assert.IsType<ConflictObjectResult>(await Control().Put(start, default)).Value);

        clock.Now = clock.Now.AddSeconds(35.4);
        settings = await Publish(settings with { Theme = "hacker", Extras = extras });
        Assert.Equal(deadline, settings.Extras!.TimerEnd);
        settings = await Publish(settings with { Extras = extras with { TimerAction = "pause" } });
        Assert.Equal(extras with { PausedSeconds = 85 }, settings.Extras);

        clock.Now = clock.Now.AddMinutes(10);
        settings = await Publish(settings with { Extras = extras with { PausedSeconds = 1 } });
        Assert.Equal(85, settings.Extras!.PausedSeconds);
        settings = await Publish(settings with { Extras = extras with { TimerAction = "resume", PausedSeconds = 1 } });
        Assert.Equal(extras with { TimerEnd = clock.Now.AddSeconds(85) }, settings.Extras);
        Assert.Equal(settings, await DisplaySettings());

        clock.Now = clock.Now.AddSeconds(85);
        Assert.IsType<BadRequestObjectResult>(await Control().Put(settings with { Extras = extras with { TimerAction = "pause" } }, default));
        Assert.Equal(settings, await DisplaySettings());
        settings = await Publish(settings with { Extras = extras with { TimerAction = "reset" } });
        Assert.Equal(extras, settings.Extras);
        Assert.Equal(settings, await DisplaySettings());
    }

    [Fact]
    public async Task InvalidCommandsAndUnsafeValuesCannotChangeTheDisplay()
    {
        var extras = new OlcExtras(ShowQr: true, ShowTimer: true);
        foreach (var invalid in new[]
        {
            extras with { QrUrl = "http://example.org" },
            extras with { QrUrl = "https://user@example.org/path" },
            extras with { QrTitle = "Øvelse\n1" },
            extras with { TimerTitle = new string('a', 41) },
            extras with { TimerMinutes = 0 },
            extras with { TimerMinutes = 181 },
            extras with { PausedSeconds = 10801 },
            extras with { TimerEnd = clock.Now, PausedSeconds = 5 },
            extras with { TimerAction = "other" },
            extras with { TimerAction = "pause", TimerEnd = clock.Now.AddMinutes(2) },
            extras with { TimerAction = "resume", PausedSeconds = 5 },
            extras with { TimerAction = "start", ShowTimer = false }
        })
            Assert.IsType<BadRequestObjectResult>(await Control().Put(OlcDisplaySettings.Default with { Extras = invalid }, default));
        Assert.Equal(OlcDisplaySettings.Default, await DisplaySettings());
    }
}
