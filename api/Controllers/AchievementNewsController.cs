using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Learning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/achievements/recent")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AchievementNewsController(AppDbContext db, AchievementFeed feed) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        if (User.Identity?.IsAuthenticated != true || UserClaims.GetSub(User) is not Guid viewer || viewer == Guid.Empty)
            return Unauthorized();

        return Ok(await feed.ReadAsync(db, viewer, ct));
    }
}
