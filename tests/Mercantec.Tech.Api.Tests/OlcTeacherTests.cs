using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Integrations.Azure;
using Mercantec.Tech.Api.Olc;
using Mercantec.Tech.Contracts;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Mercantec.Tech.Api.Tests;

public sealed class OlcTeacherTests
{
    private static readonly DateTimeOffset Monday = new(2026, 12, 14, 8, 0, 0, TimeSpan.FromHours(1));

    private static TeacherCalendarEvent Event(string subject, DateTimeOffset begin, int hours = 1) =>
        new("event", subject, begin, begin.AddHours(hours), false, null, false, null, null, false, false, "busy");

    private static OlcTeacherSchedule Plan(params TeacherCalendarEvent[] events) => new(events, ["Ekstern adresse"], []);

    [Fact]
    public void DanishWeekAndWeekendAcrossDaylightSaving()
    {
        var empty = Plan();
        Assert.Equal(Monday, empty.At(Monday.AddMinutes(-1)).ReturnsAt);
        Assert.Equal("I huset", empty.At(Monday).Status);
        Assert.Equal("I huset", empty.At(Monday.AddHours(7).AddMinutes(14)).Status);
        Assert.Equal(Monday.AddDays(1), empty.At(Monday.AddHours(7).AddMinutes(15)).ReturnsAt);
        var friday = new DateTimeOffset(2027, 3, 26, 10, 30, 0, TimeSpan.Zero);
        Assert.Equal("I huset", empty.At(friday.AddSeconds(-1)).Status);
        Assert.Equal("Fri", empty.At(friday).Status);
        Assert.Equal(new DateTimeOffset(2027, 3, 29, 8, 0, 0, TimeSpan.FromHours(2)), empty.At(friday).ReturnsAt);
    }

    [Fact]
    public void LeaveSkipsOnlyCoveredHoursAndDays()
    {
        var midnight = new DateTimeOffset(Monday.Date, TimeSpan.Zero);
        var plan = Plan(Event("Ferie", midnight, 24) with { IsAllDay = true },
            Event("Fri", Monday.AddDays(1), 2), Event("Afspadsering", Monday.AddDays(1).AddHours(2), 1));
        var back = Monday.AddDays(1).AddHours(3);
        Assert.Equal(back, plan.At(Monday.AddDays(-3).AddHours(4)).ReturnsAt);
        Assert.Equal("Fri", plan.At(Monday).Status);
        Assert.Equal(back, plan.At(Monday.AddDays(1).AddMinutes(30)).ReturnsAt);
        Assert.Equal("I huset", plan.At(back).Status);
        var afternoon = Plan(Event("Fridag", Monday.AddHours(2), 1));
        Assert.Equal(Monday.AddHours(3), afternoon.At(Monday.AddHours(2.5)).ReturnsAt);
    }

    [Fact]
    public void ExternalWorkCountsButAllDayLocationDoesNotCreateAnOvernightShift()
    {
        var day = Plan(Event("Hjemmearbejde", new DateTimeOffset(Monday.Date, TimeSpan.Zero), 24) with { IsAllDay = true });
        Assert.Equal("Eksternt", day.At(Monday).Status);
        Assert.Equal("Fri", day.At(Monday.AddHours(9)).Status);
        var sunday = Monday.AddDays(-1);
        var visit = Plan(Event("Virksomhedsbesøg", sunday));
        Assert.Equal(sunday, visit.At(sunday.AddHours(-2)).ReturnsAt);
        Assert.Equal("Eksternt", visit.At(sunday).Status);
        Assert.Equal("Eksternt", Plan(Event("Møde", Monday) with { Location = "Ekstern adresse" }).At(Monday).Status);
    }

    [Fact]
    public void RespectPrivacyAndDoNotInferLocationFromMeetingLinksOrAmbiguousAbsence()
    {
        var item = Event("Møde", Monday);
        Assert.Equal("I huset", Plan(item with { IsOnlineMeeting = true }).At(Monday).Status);
        Assert.Equal("I huset", Plan(item with { IsCancelled = true, Subject = "Fri" }).At(Monday).Status);
        Assert.Equal("I huset", Plan(item with { IsPrivate = true, Subject = "Ferie" }).At(Monday).Status);
        Assert.Equal("I huset", Plan(item with { Subject = "Frivillig workshop" }).At(Monday).Status);
        Assert.Equal("Status ukendt", Plan(item with { ShowAs = "oof" }).At(Monday).Status);
        Assert.Equal("Status ukendt", Plan(Event("Eksternt", Monday), Event("Fri", Monday)).At(Monday).Status);
    }

    [Fact]
    public async Task ScreenReadsOnlyUniqueTeacherAvatarAndMatchesCurrentMailboxCopy()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var sub = Guid.NewGuid();
        var hold = Guid.NewGuid();
        var activity = Guid.NewGuid();
        var sunday = Monday.AddDays(-1);
        db.Hold.Add(new() { Id = hold, Name = "Hold", Forloeb = new() { Id = Guid.NewGuid(), Name = "Forløb" } });
        db.HoldCalendarEvents.Add(new() { Id = activity, HoldId = hold, Title = "ABC",
            StartUtc = sunday.ToUniversalTime(), EndUtc = sunday.AddHours(1).ToUniversalTime() });
        db.HoldCalendarOutlookCopies.Add(new() { EventId = activity, Mailbox = "a@example.invalid", TargetId = "kasper", GraphEventId = "copy" });
        db.AvatarProfiles.Add(new() { UserSub = sub, SelectedAvatarId = "raymond" });
        db.GitHubAccountProfiles.Add(new() { UserSub = sub, GitHubId = 123, AuthLogin = "TeacherOne" });
        db.NotebookProfiles.Add(new() { Sub = sub, IsTeacher = true });
        await db.SaveChangesAsync();

        var options = Options.Create(new AzureGraphOptions
        {
            TenantId = "fixture", ClientId = "fixture", ClientSecret = "fixture", TeacherUpnMap = "",
            CalendarWriteTargets = "kasper=a@example.invalid;mathias=b@example.invalid"
        });
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Olc:Teachers:kasper:GitHubLogin"] = "teacherone"
        }).Build();
        using var transport = new FakeGraph(sunday);
        var graph = new AzureGraphCalendarClient(transport, options, NullLogger<AzureGraphCalendarClient>.Instance);
        var service = new OlcTeachers(db, graph, options, config);
        var result = await service.ReadAsync("kasper", sunday, default);
        Assert.Equal(new OlcTeacher("Kasper", "raymond", "I huset", null), result);
        Assert.DoesNotContain("Skjult", JsonSerializer.Serialize(result));
        var other = await service.ReadAsync("mathias", sunday, default);
        Assert.Null(other.AvatarId);
        Assert.Equal("Fri", other.Status);

        var second = Guid.NewGuid();
        db.GitHubAccountProfiles.Add(new() { UserSub = second, GitHubId = 456, AuthEmail = "a@example.invalid" });
        db.NotebookProfiles.Add(new() { Sub = second, IsTeacher = true });
        await db.SaveChangesAsync();
        Assert.Null((await service.ReadAsync("kasper", sunday, default)).AvatarId);
    }

    private sealed class FakeGraph(DateTimeOffset start) : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = request.RequestUri!.Host == "login.microsoftonline.com"
                    ? JsonContent.Create(new { access_token = "test", expires_in = 3600 })
                    : JsonContent.Create(new
                    {
                        value = new[] { new {
                            id = "copy", subject = "Skjult",
                            start = new { dateTime = start.ToString("O") },
                            end = new { dateTime = start.AddHours(1).ToString("O") }
                        } }
                    })
            });
    }
}
