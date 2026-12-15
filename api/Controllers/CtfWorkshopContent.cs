using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Ctf;

public sealed record CtfAvailability(bool Enabled);

public static class CtfWorkshopContent
{
    internal const string BrowserCookie = "Lup.Ctf.Material";
    internal const string TicketPurpose = "LUP.Ctf.Material.v1";
    internal record Ticket(Guid VersionId, Guid Sub, Guid OwnerId, Guid? AssetId, DateTime UntilUtc, bool Preview);
    internal static string StorageKey(Guid id) => $"ctf-private/{id:N}";

    public static void BindBrowser(HttpContext context, Guid sub, IDataProtectionProvider protection)
    {
        context.Response.Cookies.Append(BrowserCookie, protection.CreateProtector(BrowserCookie).Protect(sub.ToString("N")),
            new CookieOptions { HttpOnly = true, Secure = context.Request.IsHttps, IsEssential = true,
                SameSite = SameSiteMode.Strict, Path = "/api/ctf/workshop/material", MaxAge = TimeSpan.FromMinutes(30) });
    }

    internal static Ticket? ReadTicket(HttpContext context, string? ticket, IDataProtectionProvider protection)
    {
        if (string.IsNullOrEmpty(ticket) || !context.Request.Cookies.TryGetValue(BrowserCookie, out var browser)) return null;
        try
        {
            var data = JsonSerializer.Deserialize<Ticket>(protection.CreateProtector(TicketPurpose).Unprotect(ticket));
            return data is not null && data.UntilUtc > DateTime.UtcNow &&
                protection.CreateProtector(BrowserCookie).Unprotect(browser) == data.Sub.ToString("N") ? data : null;
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException) { return null; }
    }

    public static Task<CtfMaterial[]> Materials(AppDbContext db, Guid versionId, Guid sub, CancellationToken ct,
        Guid ownerId, IDataProtectionProvider protection) => Materials(db, versionId, sub, ct, ownerId, protection, false);

    internal static async Task<CtfMaterial[]> Materials(AppDbContext db, Guid versionId, Guid sub, CancellationToken ct,
        Guid ownerId, IDataProtectionProvider protection, bool preview)
    {
        var version = await db.CtfVersions.AsNoTracking().Where(v => v.Id == versionId)
            .Select(v => new { v.AssetsJson, v.Dynamic, v.Template, v.AuthorSub }).SingleAsync(ct);
        var assetIds = JsonSerializer.Deserialize<Guid[]>(version.AssetsJson)!;
        var list = new List<CtfMaterial>();
        var expires = DateTime.UtcNow.AddMinutes(15);
        var protector = protection.CreateProtector(TicketPurpose);
        string Url(Guid? id) => "/api/ctf/workshop/material?ticket=" + protector.Protect(
            JsonSerializer.Serialize(new Ticket(versionId, sub, ownerId, id, expires, preview)));
        if (version.Dynamic && version.Template == "csv") list.Add(new("målinger.csv", Url(null), false));
        if (assetIds.Length != 0)
        {
            var assets = await db.CtfWorkshopAssets.AsNoTracking()
                .Where(a => a.AuthorSub == version.AuthorSub && assetIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
            foreach (var id in assetIds)
                if (assets.TryGetValue(id, out var asset))
                    list.Add(new(asset.Name, Url(id), asset.ContentType.StartsWith("image/", StringComparison.Ordinal)));
        }
        return list.ToArray();
    }

    public static (string Description, string Code, string[] Flags) Render(CtfVersion v, Guid ownerId)
    {
        if (!v.Dynamic) return (v.Description, v.Code, JsonSerializer.Deserialize<string[]>(v.FlagsJson)!);
        var text = new StringBuilder(v.Description);
        var code = new StringBuilder(v.Code);
        var flags = new string[v.FlagCount];
        if (v.Template == "csv")
            text.Append("\n\nHent målinger.csv. Læg værdierne sammen for hver gruppe. Indsend ét flag pr. gruppe i formatet LUP{sum}.");
        if (v.Template == "code")
            text.Append("\n\nBeregn resultatet af hvert udtryk i C# og indsend det som LUP{resultat}.");
        if (v.Template == "sum")
            text.Append("\n\nFind summen på hver linje. Skriv svarene som LUP{sum}.");
        for (var i = 0; i < flags.Length; i++)
        {
            var values = Variant(v, ownerId, i);
            var (a, b, c) = values;
            if (v.Template == "lab")
            {
                flags[i] = $"LUP{{{a:x8}{b:x8}{c:x8}}}";
                continue;
            }
            if (v.Template == "code") code.Append($"\nConsole.WriteLine({a}L + {b}L * {c}L);");
            if (v.Template == "sum") text.Append($"\n{i + 1}. {a} + {b} + {c}");
            flags[i] = $"LUP{{{(v.Template == "code" ? a + b * c : a + b + c)}}}";
        }
        return (text.ToString(), code.ToString().Trim('\n'), flags);
    }

    internal static byte[] Csv(CtfVersion version, Guid owner)
    {
        var csv = new StringBuilder("gruppe,vaerdi\r\n");
        for (var i = 0; i < version.FlagCount; i++)
        {
            var (a, b, c) = Variant(version, owner, i);
            csv.Append($"{i + 1},{a}\r\n{i + 1},{b}\r\n{i + 1},{c}\r\n");
        }
        return Encoding.UTF8.GetBytes(csv.ToString());
    }

    private static (long A, long B, long C) Variant(CtfVersion v, Guid owner, int index)
    {
        var bytes = HMACSHA256.HashData(Convert.FromHexString(v.Seed), Encoding.ASCII.GetBytes($"{owner:N}/{index}"));
        long Value(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset)) % 100_000_000L + 1;
        // Reserving the last two digits for the part ensures distinct answers within a task.
        return (100 * Value(0) + index, 100 * Value(4), 100 * (Value(8) % 10_000 + 1));
    }
}
