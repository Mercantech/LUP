using System.Security.Claims;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Data.Migrations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Mercantec.Tech.Api.Tests;

public sealed class OnboardingTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        await using var db = OpenDatabase();
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync() => await _connection.DisposeAsync();

    [Theory]
    [InlineData("Student", "help", "Start rundvisningen")]
    [InlineData("Teacher", "tools", "Se onboarding for elever")]
    public async Task Seeded_welcome_and_dismissal_follow_the_account(string role, string lastStop, string replayLabel)
    {
        var account = Guid.NewGuid();
        await using (var db = OpenDatabase())
        {
            var firstSession = For(db, account, role);
            var steps = (await firstSession.Get(default)).Value!;
            Assert.Equal(new[] { "welcome", "courses", "notes", "notifications", lastStop },
                steps.Select(step => step.Stop));
            Assert.Equal("Velkommen til LUP", steps[0].Title);
            Assert.Contains("LUPP", steps[0].Text);
            Assert.Contains(replayLabel, steps[^1].Text);
            Assert.Equal(steps, (await firstSession.Get(default, "self")).Value);
            Assert.Empty(await db.OnboardingDismissals.ToListAsync());
            Assert.IsType<NoContentResult>(await firstSession.Dismiss(new(account), default));
            Assert.IsType<NoContentResult>(await firstSession.Dismiss(new(account), default));
        }

        await using var nextDatabase = OpenDatabase();
        Assert.Empty((await For(nextDatabase, account, role).Get(default)).Value!);
        Assert.Empty((await For(nextDatabase, account, "Admin").Get(default)).Value!);
        var repeat = For(nextDatabase, account, role);
        Assert.Equal(lastStop, (await repeat.Get(default, "self")).Value![^1].Stop);
        Assert.Empty((await repeat.Get(default)).Value!);
        Assert.Equal(5, (await For(nextDatabase, Guid.NewGuid(), role).Get(default)).Value!.Length);
        Assert.Equal(1, await nextDatabase.OnboardingDismissals.CountAsync());
    }

    [Fact]
    public async Task Steps_use_configured_order_and_a_changed_account_cannot_be_dismissed()
    {
        await using var db = OpenDatabase();
        db.OnboardingSteps.Add(new OnboardingStep
        {
            Audience = OnboardingStep.Student,
            Title = "Find rundt i LUP",
            Text = "Læs derefter velkomsten.",
            SortOrder = 0
        });
        await db.SaveChangesAsync();

        var student = For(db, Guid.NewGuid(), "Student");
        Assert.IsType<ConflictResult>(await student.Dismiss(new(Guid.NewGuid()), default));
        var steps = (await student.Get(default)).Value!;
        Assert.Equal(new[] { "Find rundt i LUP", "Velkommen til LUP" }, steps.Take(2).Select(step => step.Title));
        Assert.Null(steps[0].Stop);
        Assert.Equal("welcome", steps[1].Stop);
        Assert.Empty(await db.OnboardingDismissals.ToListAsync());
    }

    [Fact]
    public async Task Teacher_preview_preserves_dismissal_and_enforces_role_access()
    {
        await using var db = OpenDatabase();
        var account = Guid.NewGuid();
        var teacher = For(db, account, "Teacher");
        Assert.Equal(5, (await teacher.Get(default, "student")).Value!.Length);
        Assert.Empty(await db.OnboardingDismissals.ToListAsync());
        await teacher.Dismiss(new(account), default);
        Assert.Empty((await teacher.Get(default)).Value!);
        Assert.Equal("help", (await teacher.Get(default, "student")).Value![^1].Stop);
        Assert.Equal("tools", (await teacher.Get(default, "teacher")).Value![^1].Stop);
        Assert.Single(await db.OnboardingDismissals.ToListAsync());
        var student = For(db, Guid.NewGuid(), "Student");
        Assert.IsType<ForbidResult>((await student.Get(default, "teacher")).Result);
        Assert.IsType<ForbidResult>((await student.Get(default, "student")).Result);
        Assert.IsType<BadRequestResult>((await teacher.Get(default, "unknown")).Result);
    }

    [Fact]
    public async Task Migration_updates_original_guides_but_keeps_local_edits_and_dismissals()
    {
        await using var db = OpenDatabase();
        var account = Guid.NewGuid();
        await For(db, account, "Student").Dismiss(new(account), default);
        await db.OnboardingSteps.ExecuteDeleteAsync();
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE onboarding_steps DROP COLUMN Stop");

        var generator = db.GetService<IMigrationsSqlGenerator>();
        var legacySeeds = new HomeOnboarding().UpOperations.Concat(new OnboardingGuideSteps().UpOperations)
            .OfType<InsertDataOperation>().ToArray();
        foreach (var command in generator.Generate(legacySeeds, db.Model))
            await db.Database.ExecuteSqlRawAsync(command.CommandText);
        await db.Database.ExecuteSqlRawAsync("UPDATE onboarding_steps SET Text = 'Lokalt indhold' WHERE Id = -3");

        foreach (var command in generator.Generate(new OnboardingTourStops().UpOperations, db.Model))
            await db.Database.ExecuteSqlRawAsync(command.CommandText);

        var steps = await db.OnboardingSteps.ToListAsync();
        Assert.Equal(10, steps.Count);
        var custom = Assert.Single(steps, s => s.Id == -3);
        Assert.Equal("Lokalt indhold", custom.Text);
        Assert.Null(custom.Stop);
        Assert.All(steps.Where(s => s.Id != -3), s => Assert.NotNull(s.Stop));
        Assert.Empty((await For(db, account, "Student").Get(default)).Value!);
    }

    private AppDbContext OpenDatabase() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    private static OnboardingController For(AppDbContext db, Guid subject, string role) => new(db)
    {
        ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new("sub", subject.ToString()), new("role", role)], "test"))
            }
        }
    };
}
