using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Pages.OLC;

namespace Mercantec.Tech.Web.Tests;

public sealed class OlcPlacementTests
{
    private static readonly OlcDisplaySettings Default = OlcDisplaySettings.Default;

    [Fact]
    public void Compact_schedule_and_deployments_respect_the_configured_maximum()
    {
        var small = new OlcBox(0, 0, 4, 4);
        Assert.Equal(2, small.ScheduleCapacity(6));
        Assert.Equal(1, small.ScheduleCapacity(1));
        Assert.Equal(3, small.DeploymentCapacity(12, true));
        Assert.Equal(4, small.DeploymentCapacity(12, false));
        Assert.Equal(2, small.DeploymentCapacity(2, true));

        var wide = new OlcBox(0, 0, 8, 4);
        Assert.Equal(6, wide.DeploymentCapacity(12, true));
        Assert.Equal(1, wide.DeploymentColumns(3, true));
        Assert.Equal(2, wide.DeploymentColumns(4, true));
    }

    [Fact]
    public void Four_card_view_prioritizes_deployments_and_respects_custom_boxes()
    {
        var settings = Default with { Extras = new(ShowQuote: true), DeploymentCount = 4 };
        var layout = OlcLayout.Resolve(settings);
        Assert.True(layout.IsValid(settings));
        Assert.Equal(3, layout.Teachers.H);
        Assert.Equal(5, layout.Deployments.H);
        Assert.Equal(4, layout.Deployments.DeploymentCapacity(settings.DeploymentCount, true));
        var custom = layout with { Teachers = new(7, 0, 5, 4), Deployments = new(7, 4, 5, 4) };
        Assert.Equal(custom, OlcLayout.Resolve(settings with { Layout = custom }));
        Assert.Equal(4, custom.Deployments.DeploymentCapacity(4, true));
    }

    [Fact]
    public void Dragging_schedule_across_the_screen_swaps_columns_without_changing_card_sizes()
    {
        var right = OlcPlacement.Adjust(Default, OlcPanel.Schedule, 5, 0, resize: false);
        Assert.Equal(new OlcLayout(new(5, 0, 7, 12), new(0, 0, 5, 3), new(0, 3, 5, 9)), right);
        var left = OlcPlacement.Adjust(Default with { Layout = right }, OlcPanel.Schedule, -5, 0, resize: false);
        Assert.Equal(OlcLayout.Resolve(Default), left);
    }

    [Theory]
    [InlineData(OlcPanel.Teachers, 9)]
    [InlineData(OlcPanel.Deployments, -3)]
    public void Either_card_can_reverse_the_order_of_the_right_stack(OlcPanel panel, int dy)
    {
        var result = OlcPlacement.Adjust(Default, panel, 0, dy, resize: false);
        Assert.Equal(new OlcLayout(new(0, 0, 7, 12), new(7, 9, 5, 3), new(7, 0, 5, 9)), result);
    }

    [Fact]
    public void Expanding_a_column_stops_before_it_would_force_neighbours_off_screen()
    {
        var result = OlcPlacement.Adjust(Default, OlcPanel.Schedule, int.MaxValue, 0, resize: true);
        Assert.Equal(new OlcLayout(new(0, 0, 8, 12), new(8, 0, 4, 3), new(8, 3, 4, 9)), result);
    }

    [Fact]
    public void Repeated_arrow_steps_can_cross_a_gap_too_small_to_leave_room_for_the_other_cards()
    {
        var settings = Default;
        while (OlcLayout.Resolve(settings).Schedule.X < 5)
        {
            var before = OlcLayout.Resolve(settings).Schedule;
            var next = OlcPlacement.Adjust(settings, OlcPanel.Schedule, 1, 0, resize: false);
            Assert.True(next.IsValid(settings));
            Assert.True(next.Schedule.X > before.X);
            settings = settings with { Layout = next };
        }
        Assert.Equal(settings.Layout, OlcPlacement.Adjust(settings, OlcPanel.Schedule, 1, 0, resize: false));
    }

    [Fact]
    public void Hidden_cards_neither_move_nor_block_use_of_the_whole_screen()
    {
        var settings = Default with { ShowSchedule = false, ShowTeachers = false };
        var original = OlcLayout.Resolve(settings);
        Assert.Equal(original, OlcPlacement.Adjust(settings, OlcPanel.Schedule, -5, -8, resize: true));
        var small = OlcPlacement.Adjust(settings, OlcPanel.Deployments, int.MinValue, int.MinValue, resize: true);
        Assert.Equal(original with { Deployments = new(0, 0, 4, 4) }, small);
        var moved = OlcPlacement.Adjust(settings with { Layout = small }, OlcPanel.Deployments, 99, 99, resize: false);
        Assert.Equal(small with { Deployments = new(8, 8, 4, 4) }, moved);
    }

    [Theory]
    [InlineData("Automatisk")]
    [InlineData("Spejlvendt")]
    [InlineData("Kolonner")]
    [InlineData("Dokploy i fokus")]
    public void Every_preset_tiles_the_entire_screen_for_all_511_nonempty_selections(string preset)
    {
        for (var mask = 1; mask < 512; mask++)
        {
            var settings = Selection(mask);
            var active = Enum.GetValues<OlcPanel>().Where(settings.Visible).ToArray();
            Assert.Equal(System.Numerics.BitOperations.PopCount((uint)mask), active.Length);
            var layout = OlcLayout.Arrange(active, preset);
            Assert.True(layout.IsValid(settings));
            Assert.Equal(144, active.Sum(p => layout[p].W * layout[p].H));
            if (preset == "Automatisk") Assert.Equal(OlcLayout.Resolve(settings), layout);
            if (preset == "Dokploy i fokus" && settings.ShowDeployments)
                Assert.Equal(active.Max(p => layout[p].W * layout[p].H), layout.Deployments.W * layout.Deployments.H);
        }
    }

    [Fact]
    public void Legacy_layout_remains_usable_and_reflows_if_an_extra_card_is_enabled()
    {
        var old = OlcLayout.Resolve(Default);
        var json = System.Text.Json.JsonSerializer.Serialize(new { old.Schedule, old.Teachers, old.Deployments });
        var legacy = System.Text.Json.JsonSerializer.Deserialize<OlcLayout>(json)!;
        Assert.Equal(old, legacy);
        Assert.True(legacy.IsValid(Default));

        var expanded = Default with { Layout = legacy, Extras = new(ShowTimer: true) };
        Assert.False(legacy.IsValid(expanded));
        var layout = OlcLayout.Resolve(expanded);
        Assert.True(layout.IsValid(expanded));
        Assert.False((layout with { Timer = layout.Schedule }).IsValid(expanded));
        Assert.False((layout with { Timer = null! }).IsValid(expanded));
        Assert.False((layout with { Qr = new(0, 0, 4, 3) }).IsValid(expanded));
        Assert.False(layout.IsValid(Selection(0)));
    }

    [Fact]
    public void Dragging_a_timer_on_a_full_board_exchanges_just_the_two_slots()
    {
        var settings = Selection(127);
        var original = OlcLayout.Resolve(settings);
        var dx = original.Next.X - original.Timer.X;
        var dy = original.Next.Y - original.Timer.Y;
        var moved = OlcPlacement.Adjust(settings, OlcPanel.Timer, dx, dy, resize: false);
        Assert.Equal(original with { Timer = original.Next, Next = original.Timer }, moved);
    }

    [Fact]
    public void Growing_a_fourth_card_can_reclaim_space_from_the_adjacent_column()
    {
        var settings = Selection(15);
        var layout = OlcPlacement.Adjust(settings, OlcPanel.Schedule, int.MaxValue, 0, resize: true);
        Assert.True(layout.IsValid(settings));
        Assert.Equal(new OlcBox(0, 0, 8, 12), layout.Schedule);
        Assert.Equal(4, layout.Next.W);
        Assert.Equal(4, layout.Deployments.W);
        Assert.Equal(4, layout.Teachers.W);
    }

    [Fact]
    public void A_quote_can_swap_places_with_the_schedule_in_an_eight_card_layout()
    {
        var settings = Selection(255);
        var original = OlcLayout.Resolve(settings);
        var moved = OlcPlacement.Adjust(settings, OlcPanel.Quote,
            original.Schedule.X - original.Quote.X, original.Schedule.Y - original.Quote.Y, resize: false);
        Assert.Equal(original with { Quote = original.Schedule, Schedule = original.Quote }, moved);
        Assert.True(moved.IsValid(settings));
    }

    [Fact]
    public void A_short_message_can_swap_slots_on_a_full_board_without_losing_its_height()
    {
        var settings = Selection(511);
        var layout = OlcPlacement.Adjust(settings, OlcPanel.Message, 0, -2, true);
        var target = layout.Schedule;
        var moved = OlcPlacement.Adjust(settings with { Layout = layout }, OlcPanel.Message,
            target.X - layout.Message.X, target.Y - layout.Message.Y, false);
        Assert.True(moved.IsValid(settings));
        Assert.Equal(target with { H = 2 }, moved.Message);
        Assert.Equal(layout.Message with { H = 4 }, moved.Schedule);
    }

    [Fact]
    public void Adding_a_message_preserves_free_space_and_splits_only_one_card_on_a_full_legacy_screen()
    {
        var old = new OlcLayout(new(0, 0, 6, 12), new(6, 0, 6, 3), new(6, 3, 6, 9));
        var settings = Default with { Layout = old, Message = "Pause" };
        var expanded = OlcLayout.PlaceMessage(settings).Layout!;
        Assert.True(expanded.IsValid(settings));
        Assert.Equal(old.Teachers, expanded.Teachers);
        Assert.Equal(old.Deployments, expanded.Deployments);
        Assert.Equal(new OlcBox(0, 8, 6, 4), expanded.Message);
        var free = old with { Schedule = new(0, 0, 6, 10) };
        var filled = OlcLayout.PlaceMessage(settings with { Layout = free }).Layout!;
        Assert.Equal(free with { Message = new(0, 10, 4, 2) }, filled);
        Assert.Equal(filled, OlcLayout.PlaceMessage(settings with { Layout = filled }).Layout);
    }

    private static OlcDisplaySettings Selection(int mask) => Default with
    {
        ShowSchedule = (mask & 1) != 0, ShowTeachers = (mask & 2) != 0, ShowDeployments = (mask & 4) != 0,
        Message = (mask & 256) != 0 ? "Velkommen" : null,
        Extras = new((mask & 8) != 0, (mask & 16) != 0, (mask & 32) != 0, (mask & 64) != 0, ShowQuote: (mask & 128) != 0)
    };

    [Fact]
    public void Sequences_of_moves_and_resizes_keep_every_combination_within_the_grid()
    {
        var rng = new Random(143);
        for (var mask = 1; mask < 512; mask++)
        {
            var settings = Selection(mask);
            var active = Enum.GetValues<OlcPanel>().Where(settings.Visible).ToArray();
            for (var i = 0; i < 100; i++)
            {
                var panel = active[rng.Next(active.Length)];
                var previous = OlcLayout.Resolve(settings);
                var before = previous[panel];
                var resize = i % 2 == 0;
                var layout = OlcPlacement.Adjust(settings, panel, rng.Next(-14, 15), rng.Next(-14, 15), resize);
                Assert.True(layout.IsValid(settings));
                var after = layout[panel];
                if (resize) Assert.Equal((before.X, before.Y), (after.X, after.Y));
                else if (active.Length <= 3) Assert.Equal((before.W, before.H), (after.W, after.H));
                else Assert.True((before.W, before.H) == (after.W, after.H) || active.Any(p => previous[p] == after));
                settings = settings with { Layout = layout };
            }
        }
    }
}
