using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Rlgl;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Mercantec.Tech.Api.Tests;

public class RlglEndpointTests
{
    [Fact]
    public async Task TeacherStudentAndArduinoUseTheSameTrackWithoutARoomCode()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        builder.Logging.ClearProviders();
        builder.Services.AddControllers().AddApplicationPart(typeof(RlglController).Assembly);
        builder.Services.AddAuthentication("RlglTest")
            .AddScheme<AuthenticationSchemeOptions, TestAuthentication>("RlglTest", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton<RlglGame>();
        builder.Services.AddSingleton<RlglDeviceKey>();

        await using var app = builder.Build();
        app.UseWebSockets();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var ct = timeout.Token;
        await app.StartAsync(ct);

        var address = new Uri(app.Urls.Single());
        using var client = new HttpClient { BaseAddress = address };
        using var anonymous = await client.GetAsync("/api/rlgl/snapshot", ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        client.DefaultRequestHeaders.Add("X-Test-Role", "elev");
        var initial = await client.GetFromJsonAsync<RlglSnapshot>("/api/rlgl/snapshot", ct);
        Assert.Equal(1, initial!.Round);
        using var forbiddenControl = await client.PostAsJsonAsync("/api/rlgl/control", new RlglControl("green"), ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenControl.StatusCode);
        using var forbiddenKey = await client.GetAsync("/api/rlgl/device-key", ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenKey.StatusCode);

        using var teacher = new HttpClient { BaseAddress = address };
        teacher.DefaultRequestHeaders.Add("X-Test-Role", "underviser");
        using var keyResponse = await teacher.GetAsync("/api/rlgl/device-key", ct);
        keyResponse.EnsureSuccessStatusCode();
        Assert.True(keyResponse.Headers.CacheControl?.NoStore);
        var key = (await keyResponse.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("key").GetString();
        using var green = await teacher.PostAsJsonAsync("/api/rlgl/control", new RlglControl("green"), ct);
        green.EnsureSuccessStatusCode();

        using var device = new ClientWebSocket();
        await device.ConnectAsync(new UriBuilder(address) { Scheme = "ws", Path = "/api/rlgl/connect" }.Uri, ct);
        await Send(device, new { key, deviceId = "123456789ABC" }, ct);
        for (var i = 0; i < 2; i++)
        {
            await Send(device, new RlglTelemetry(-20, -20, 1, true, 0), ct);
            Assert.Null((await ReceiveState(device, ct)).Place);
            await Task.Delay(250, ct);
        }
        await Send(device, new RlglTelemetry(-20, -20, 1, true, 0), ct);
        var deviceState = await ReceiveState(device, ct);
        Assert.Equal("green", deviceState.Light);
        Assert.Equal(1, deviceState.Place);

        var live = await client.GetFromJsonAsync<RlglSnapshot>("/api/rlgl/snapshot", ct);
        Assert.Equal("green", live!.Light);
        Assert.Equal(1, Assert.Single(live.Players).Place);

        using var reset = await teacher.PostAsJsonAsync("/api/rlgl/control", new RlglControl("idle", Reset: true), ct);
        reset.EnsureSuccessStatusCode();
        await Send(device, new RlglTelemetry(-20, -20, 1, true, 0), ct);
        var next = await ReceiveState(device, ct);
        Assert.Equal("idle", next.Light);
        Assert.Equal(2, next.Round);
        Assert.Null(next.Place);

        using var red = await teacher.PostAsJsonAsync("/api/rlgl/control", new RlglControl("red"), ct);
        red.EnsureSuccessStatusCode();
        var unmeasured = new RlglTelemetry(null, null, 0, false, null);
        await Send(device, unmeasured, ct);
        var redState = await ReceiveState(device, ct);
        Assert.NotNull(redState.RedPhase);
        Assert.False(redState.IsOut);

        await Task.Delay(250, ct);
        await Send(device, unmeasured with { MotionRedPhase = redState.RedPhase }, ct);
        Assert.True((await ReceiveState(device, ct)).IsOut);
        var eliminated = await client.GetFromJsonAsync<RlglSnapshot>("/api/rlgl/snapshot", ct);
        Assert.True(Assert.Single(eliminated!.Players).IsOut);
    }

    private static Task Send(ClientWebSocket socket, object message, CancellationToken ct) =>
        socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web)),
            WebSocketMessageType.Text, true, ct);

    private static async Task<RlglDeviceState> ReceiveState(ClientWebSocket socket, CancellationToken ct)
    {
        var buffer = new ArraySegment<byte>(new byte[1024]);
        var packet = await socket.ReceiveAsync(buffer, ct);
        Assert.True(packet.EndOfMessage);
        Assert.Equal(WebSocketMessageType.Text, packet.MessageType);
        return JsonSerializer.Deserialize<RlglDeviceState>(buffer.AsSpan(0, packet.Count), JsonSerializerOptions.Web)!;
    }

    private sealed class TestAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-Role", out var role))
                return Task.FromResult(AuthenticateResult.NoResult());
            var principal = new ClaimsPrincipal(new ClaimsIdentity(
                [new("sub", Guid.NewGuid().ToString()), new("role", role.ToString())], Scheme.Name));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
        }
    }
}
