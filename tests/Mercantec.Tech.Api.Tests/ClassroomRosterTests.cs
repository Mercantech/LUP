using System.Security.Claims;
using Mercantec.Tech.Api.Classroom;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed class ClassroomRosterTests
{
    [Fact]
    public void Parses_GHC_lists_and_quoted_CSV_without_weakening_the_filter()
    {
        var plain = ClassroomRosterRules.Parse("@Lup-Elev;anden@example.org\n@lup-elev");
        Assert.Equal(2, plain.Length);
        Assert.Contains(plain, m => m.GitHubLogin == "lup-elev");
        var csv = ClassroomRosterRules.Parse("E-mail;GitHub;Navn\nada@example.org;@Ada;\"Lovelace, Ada\"");
        Assert.Equal(new ClassroomRosterMember("ada@example.org", "ada", "Lovelace, Ada"), Assert.Single(csv));
        Assert.Throws<FormatException>(() => ClassroomRosterRules.Parse("name,email\nNavn,"));
        Assert.Throws<FormatException>(() => ClassroomRosterRules.Parse("github\nhttps://github.com/anden"));
        Assert.Throws<FormatException>(() => ClassroomRosterRules.Parse("github,name\nada,\"fejl"));
    }

    [Fact]
    public async Task Roster_edits_require_current_version_and_teaching_access_and_match_only_own_hold()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var owner = Guid.NewGuid();
        var hold = new Hold { Id = Guid.NewGuid(), Name = "H3", Forloeb = new() { Id = Guid.NewGuid(), CreatedBySub = owner } };
        db.Hold.Add(hold);
        await db.SaveChangesAsync();
        var controller = new ClassroomRostersController(db, new(db));
        void SignIn(Guid sub) => controller.ControllerContext = new() { HttpContext = new DefaultHttpContext {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", sub.ToString()), new Claim("role", "Teacher")], "test")) } };
        SignIn(owner);
        var result = Assert.IsType<OkObjectResult>(await controller.Create(hold.Id, new("Team", "lup-elev"), default));
        var list = Assert.IsType<ClassroomRosterDetail>(result.Value);
        Assert.True(await ClassroomRosterRules.AllowsAsync(db, hold.Id, list.Id, null, "LUP-Elev", default));
        Assert.False(await ClassroomRosterRules.AllowsAsync(db, Guid.NewGuid(), list.Id, null, "LUP-Elev", default));
        Assert.False(await ClassroomRosterRules.AllowsAsync(db, hold.Id, list.Id, null, null, default));
        Assert.IsType<ConflictObjectResult>(await controller.Update(hold.Id, list.Id, new("Ny", "anden", list.Version - 1), default));
        SignIn(Guid.NewGuid());
        Assert.IsType<NotFoundResult>(await controller.Get(hold.Id, list.Id, default));
        Assert.IsType<NotFoundResult>(await controller.Delete(hold.Id, list.Id, list.Version, default));
        SignIn(owner);
        Assert.IsType<NoContentResult>(await controller.Delete(hold.Id, list.Id, list.Version, default));
    }
}
