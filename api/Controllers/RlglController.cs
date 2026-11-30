using System.Net.WebSockets;
using System.Text.Json;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Rlgl;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Mercantec.Tech.Api.Controllers;

[ApiController]
[Route("api/rlgl")]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class RlglController(RlglGame game, RlglDeviceKey deviceKey) : ControllerBase
{
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;
    private static readonly SemaphoreSlim Slots = new(128, 128);
    private sealed record Hello(string? Key, string? DeviceId);

    [HttpGet("snapshot")]
    public ActionResult<RlglSnapshot> Snapshot() => game.Snapshot(DateTimeOffset.UtcNow);

    [HttpGet("device-key")]
    public IActionResult DeviceKey() => CanManage() ? Ok(new { key = deviceKey.Value }) : Forbid();

    [HttpPost("control")]
    public IActionResult Control([FromBody] RlglControl control)
    {
        if (!CanManage()) return Forbid();
        return game.Control(control) ? NoContent() : BadRequest();
    }

    private bool CanManage() => UserClaims.IsTeacher(User) && UserClaims.GetSub(User).HasValue;

    [AllowAnonymous, HttpGet("connect")]
    public async Task Connect(CancellationToken ct)
    {
        if (!HttpContext.WebSockets.IsWebSocketRequest) { Response.StatusCode = 400; return; }
        if (!string.IsNullOrEmpty(Request.Headers.Origin)) { Response.StatusCode = 403; return; }
        if (!Slots.Wait(0)) { Response.StatusCode = 429; return; }

        try
        {
            using var socket = await HttpContext.WebSockets.AcceptWebSocketAsync();
            var session = Guid.NewGuid();
            string? connectedId = null;
            try
            {
                using var handshake = CancellationTokenSource.CreateLinkedTokenSource(ct);
                handshake.CancelAfter(TimeSpan.FromSeconds(5));
                var hello = await Receive<Hello>(socket, handshake.Token);
                if (hello is not { DeviceId: { } deviceId } || !deviceKey.Matches(hello.Key)) return;
                var id = deviceId.ToUpperInvariant();
                if (!game.JoinDevice(id, session)) return;
                connectedId = id;

                while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeout.CancelAfter(TimeSpan.FromSeconds(20));
                    var telemetry = await Receive<RlglTelemetry>(socket, timeout.Token);
                    if (telemetry is null) break;
                    var state = game.Record(id, session, telemetry, DateTimeOffset.UtcNow);
                    if (state is null) break;
                    await socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(state, Json)),
                        WebSocketMessageType.Text, true, timeout.Token);
                    await Task.Delay(100, ct);
                }
            }
            catch (Exception e) when (e is OperationCanceledException or WebSocketException or JsonException or InvalidDataException) { }
            finally
            {
                if (connectedId is not null) game.Disconnect(connectedId, session);
                socket.Abort();
            }
        }
        finally { Slots.Release(); }
    }

    private static async Task<T?> Receive<T>(WebSocket socket, CancellationToken ct) where T : class
    {
        var bytes = new byte[1024];
        var length = 0;
        while (true)
        {
            if (length == bytes.Length) throw new InvalidDataException("Message too large.");
            var result = await socket.ReceiveAsync(new ArraySegment<byte>(bytes, length, bytes.Length - length), ct);
            if (result.MessageType == WebSocketMessageType.Close) return null;
            if (result.MessageType != WebSocketMessageType.Text) throw new InvalidDataException("Text expected.");
            length += result.Count;
            if (result.EndOfMessage) return JsonSerializer.Deserialize<T>(bytes.AsSpan(0, length), Json);
        }
    }
}
