using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace Mercantec.Tech.Api.Emojis;

internal sealed class EmojiContentTickets(IDataProtectionProvider protection)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);
    private readonly IDataProtector protector = protection.CreateProtector("Mercantec.CustomEmoji.v1");

    public string ContentUrl(Guid id, DateTimeOffset? validUntil = null)
    {
        var expires = DateTimeOffset.UtcNow.Add(Lifetime);
        if (validUntil is { } end && end < expires) expires = end;
        var token = protector.Protect(JsonSerializer.Serialize(new EmojiTicket(id, expires)));
        return $"/api/emojis/{id}/content?ticket={Uri.EscapeDataString(token)}";
    }

    public bool IsValid(Guid id, string? ticket)
    {
        if (string.IsNullOrEmpty(ticket) || ticket.Length > 4096) return false;
        try
        {
            var data = JsonSerializer.Deserialize<EmojiTicket>(protector.Unprotect(ticket));
            return data is not null && data.EmojiId == id && data.ExpiresAtUtc > DateTimeOffset.UtcNow
                && data.ExpiresAtUtc <= DateTimeOffset.UtcNow.Add(Lifetime).AddMinutes(2);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException) { return false; }
    }

    private sealed record EmojiTicket(Guid EmojiId, DateTimeOffset ExpiresAtUtc);
}
