using System.Security.Cryptography;
using System.Text.Json;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Learning;

internal static class GroupCreation
{
    internal static async Task<LearningGroup?> SaveAsync(AppDbContext db, LearningGroup group, Guid? key, CancellationToken ct)
    {
        async Task<LearningGroup?> Find() => await db.LearningGroups.AsNoTracking().Include(g => g.Members)
            .ThenInclude(m => m.Membership).FirstOrDefaultAsync(g => g.HoldId == group.HoldId &&
                g.BatchRequestId == key && g.BatchOrdinal == 0, ct);
        if (key.HasValue)
        {
            group.BatchRequestId = key;
            group.BatchOrdinal = 0;
            group.BatchFingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { group.HoldId, group.GroupSetId, group.Name, members = group.Members.Select(m => m.MembershipId).Order() })));
            if (await Find() is { } saved) return saved.BatchFingerprint == group.BatchFingerprint ? saved : null;
        }
        db.LearningGroups.Add(group);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) when (key.HasValue)
        {
            db.ChangeTracker.Clear();
            if (await Find() is not { } saved) throw;
            return saved.BatchFingerprint == group.BatchFingerprint ? saved : null;
        }
        return group;
    }
}
