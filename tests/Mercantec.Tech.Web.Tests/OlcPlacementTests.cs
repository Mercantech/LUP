using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Pages.OLC;

namespace Mercantec.Tech.Web.Tests;

public sealed class OlcPlacementTests
{
    private static readonly OlcDisplaySettings Default = OlcDisplaySettings.Default;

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

    [Fact]
    public void Sequences_of_moves_and_resizes_keep_every_combination_within_the_grid()
    {
        var rng = new Random(143);
        for (var mask = 1; mask < 8; mask++)
        {
            var settings = Default with
            {
                ShowSchedule = (mask & 1) != 0, ShowTeachers = (mask & 2) != 0, ShowDeployments = (mask & 4) != 0
            };
            for (var i = 0; i < 250; i++)
            {
                var panel = (OlcPanel)(i % 3);
                var before = OlcLayout.Resolve(settings)[panel];
                var resize = i % 2 == 0;
                var layout = OlcPlacement.Adjust(settings, panel, rng.Next(-14, 15), rng.Next(-14, 15), resize);
                Assert.True(layout.IsValid(settings));
                var after = layout[panel];
                if (resize) Assert.Equal((before.X, before.Y), (after.X, after.Y));
                else Assert.Equal((before.W, before.H), (after.W, after.H));
                settings = settings with { Layout = layout };
            }
        }
    }
}
