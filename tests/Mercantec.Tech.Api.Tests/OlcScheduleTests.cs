using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Olc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed class OlcScheduleTests : IAsyncLifetime
{
    private readonly AppDbContext db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlite("Data Source=:memory:").Options);

    public async Task InitializeAsync()
    {
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
    }

    public Task DisposeAsync() => db.DisposeAsync().AsTask();

    private Guid Class(string name, bool archived = false)
    {
        var hold = new Hold
        {
            Id = Guid.NewGuid(), Name = name, Archived = archived,
            Forloeb = new() { Id = Guid.NewGuid(), Name = "Fiktivt forløb", CreatedBySub = Guid.NewGuid() }
        };
        db.Hold.Add(hold);
        return hold.Id;
    }

    private void Lesson(Guid id, string title, DateTimeOffset start, string kind = "teaching", string? mode = null)
    {
        db.HoldCalendarEvents.Add(new()
        {
            Id = Guid.NewGuid(), HoldId = id, Title = title, Kind = kind, AttendanceMode = mode,
            StartUtc = start.ToUniversalTime(), EndUtc = start.AddHours(1).ToUniversalTime()
        });
    }

    [Fact]
    public async Task ShowsOnlySharedActivitiesAndKeepsFinishedClassesUntilTheDayEnds()
    {
        var now = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.FromHours(1));
        var h2 = Class("H2");
        var h1 = Class("H1");
        Lesson(h2, "Prøve", now.AddMinutes(-60), "exam");
        Lesson(h1, "Projekt", now.AddHours(2), "workshop");
        Lesson(h1, "Fællesmøde", now.AddHours(1), "other");
        Lesson(h1, "SQL", now, mode: "online");
        Lesson(Class("GF2"), "Værksted", now.AddHours(1), "workshop");
        Lesson(Class("Skjult", archived: true), "Arkiv", now);
        Lesson(Class("Skjult quest"), "Eget arbejde", now, "quest");
        Lesson(Class("Skjult frist"), "Aflevering", now, "deadline");
        await db.SaveChangesAsync();

        var day = await new OlcSchedule(db).ReadAsync(now, default);
        Assert.Equal(new DateOnly(2026, 12, 15), day.Date);
        Assert.Equal(new[] { "GF2", "H1", "H2" }, day.Classes.Select(c => c.Name));
        Assert.Null(day.Classes[0].Current);
        Assert.Equal("Værksted", day.Classes[0].Next?.Title);
        Assert.Equal("SQL", day.Classes[1].Current?.Title);
        Assert.Equal("Fællesmøde", day.Classes[1].Next?.Title);
        Assert.Null(day.Classes[2].Current);
        Assert.Null(day.Classes[2].Next);
    }

    [Fact]
    public async Task DetailShowsTheEntireDayInOrderWithOnlyPublicActivityFields()
    {
        var now = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.FromHours(1));
        var id = Class("H1");
        Lesson(id, "Selvstudie", now.AddHours(3), "workshop", "home");
        Lesson(id, "Arkitektur", now, "teaching", "online");
        Lesson(id, "Morgenmøde", now.AddHours(-2), "other", "physical");
        Lesson(id, "Projektprøve", now.AddHours(2), "exam", "intern-kode");
        Lesson(id, "Skjult opgave", now.AddHours(1), "quest");
        Lesson(id, "I morgen", now.AddDays(1));
        foreach (var item in db.HoldCalendarEvents.Local)
        {
            item.Description = "Intern beskrivelse";
            item.Location = "Internt lokale";
        }
        await db.SaveChangesAsync();

        var day = await new OlcSchedule(db).ReadAsync(now, default);
        var group = Assert.Single(day.Classes);
        Assert.NotNull(group.Lessons);
        Assert.Equal(new[] { "Morgenmøde", "Arkitektur", "Projektprøve", "Selvstudie" },
            group.Lessons.Select(l => l.Title));
        Assert.Equal(new[] { "other", "teaching", "exam", "workshop" }, group.Lessons.Select(l => l.Kind));
        Assert.Equal(new[] { "physical", "online", null, "home" }, group.Lessons.Select(l => l.AttendanceMode));
        Assert.Equal(group.Lessons[1], group.Current);
        Assert.Equal(group.Lessons[2], group.Next);
        Assert.Null(group.Following);
        var json = System.Text.Json.JsonSerializer.Serialize(day);
        Assert.DoesNotContain("Intern", json);
        Assert.DoesNotContain(id.ToString(), json);
    }

    [Fact]
    public async Task AtLastEndSkipsLongBreakAndUsesFirstLessonOfNextActiveDay()
    {
        var now = new DateTimeOffset(2026, 6, 26, 9, 30, 0, TimeSpan.Zero);
        Lesson(Class("H1"), "Før sommerferien", now.AddHours(-1));
        Lesson(Class("Skjult", archived: true), "Arkiv", now.AddDays(1));
        Lesson(Class("Quest"), "Sommeropgave", now.AddDays(5), "quest");
        var h3 = Class("H3");
        var autumn = new DateTimeOffset(2026, 8, 24, 6, 0, 0, TimeSpan.Zero);
        Lesson(h3, "Databaser", autumn.AddHours(3));
        Lesson(h3, "Velkomst", autumn, "other");
        Lesson(Class("H2"), "Følgende dag", autumn.AddDays(1));
        await db.SaveChangesAsync();

        var schedule = new OlcSchedule(db);
        var day = await schedule.ReadAsync(now, default);
        Assert.Equal(new DateOnly(2026, 8, 24), day.Date);
        var item = Assert.Single(day.Classes);
        Assert.Equal("H3", item.Name);
        Assert.Null(item.Current);
        Assert.Equal("Velkomst", item.Next?.Title);
        var later = Assert.Single(day.Later!);
        Assert.Equal("H2", later.ClassName);
        Assert.Equal("Følgende dag", later.Title);
        Assert.Equal(8, later.Start.Hour);
        Assert.Equal("Databaser", item.Following?.Title);
        Assert.NotNull(item.Lessons);
        Assert.Equal(new[] { item.Next, item.Following }, item.Lessons);
        Assert.Equal(8, item.Next!.Start.Hour);
        Assert.Equal(TimeSpan.FromHours(2), item.Next.Start.Offset);
        Assert.Empty((await schedule.ReadAsync(autumn.AddDays(3), default)).Classes);
    }

    [Fact]
    public async Task DanishMidnightSeparatesActivitiesOnTheShortDayAtDaylightSavingTime()
    {
        var midnight = new DateTimeOffset(2026, 3, 28, 23, 0, 0, TimeSpan.Zero);
        Lesson(Class("I går"), "Slut", midnight.AddHours(-1));
        Lesson(Class("I gang"), "Over midnat", midnight.AddMinutes(-30));
        Lesson(Class("I dag"), "Aften", midnight.AddHours(22));
        Lesson(Class("I morgen"), "Ny dag", midnight.AddHours(23));
        await db.SaveChangesAsync();

        var day = await new OlcSchedule(db).ReadAsync(midnight, default);
        Assert.Equal(new DateOnly(2026, 3, 29), day.Date);
        Assert.Equal(new[] { "I dag", "I gang" }, day.Classes.Select(c => c.Name));
        Assert.Equal("Over midnat", day.Classes[1].Current?.Title);
        Assert.Equal(23, day.Classes[0].Next!.Start.Hour);
    }
}
