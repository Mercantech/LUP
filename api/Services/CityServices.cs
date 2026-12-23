using System.Threading.RateLimiting;
using Mercantec.Tech.Api.Auth;

namespace Mercantec.Tech.Api.Services;

public static class CityServices
{
    public const string Policy = "city";

    public static IServiceCollection AddCity(this IServiceCollection services) =>
        services.AddRateLimiter(options => options.AddPolicy(Policy, context =>
            RateLimitPartition.GetSlidingWindowLimiter(UserClaims.GetSub(context.User) ?? Guid.Empty,
                _ => new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = 240, Window = TimeSpan.FromMinutes(1), SegmentsPerWindow = 6
                })));
}
