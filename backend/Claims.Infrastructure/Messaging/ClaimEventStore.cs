using Claims.Application.Notifications;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Claims.Infrastructure;

public sealed class ClaimEventStore(TenantDbFactory factory) : INotificationReader
{
    public async Task<IReadOnlyList<ClaimEventOutbox>> Pending(CancellationToken ct)
    {
        await using var db = factory.Shared();
        return await db.ClaimEventOutbox.AsNoTracking().Where(x => x.PublishedAt == null).OrderBy(x => x.OccurredAt).ThenBy(x => x.Id).Take(25).ToListAsync(ct);
    }
    public async Task MarkPublished(Guid eventId, CancellationToken ct)
    {
        await using var db = factory.Shared();
        var now = DateTimeOffset.UtcNow;
        await db.ClaimEventOutbox.Where(x => x.Id == eventId && x.PublishedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.PublishedAt, now), ct);
    }
    public async Task<bool> RecordNotification(Guid eventId, CancellationToken ct)
    {
        await using var db = factory.Shared();
        if (!await db.ClaimEventOutbox.AsNoTracking().AnyAsync(e => e.Id == eventId, ct)) return false;
        try
        {
            // The database event, not the untrusted Kafka payload, determines tenant and recipient.
            await db.Database.ExecuteSqlInterpolatedAsync($@"INSERT INTO shared.ClaimNotifications (EventId, TenantId, RecipientId, ClaimId, ClaimReference, CreatedAt)
                SELECT e.Id, e.TenantId, e.RecipientId, e.ClaimId, e.ClaimReference, e.OccurredAt
                FROM shared.ClaimEventOutbox e JOIN shared.Users u ON u.Id=e.RecipientId AND u.TenantId=e.TenantId AND u.[Role]='Claimant'
                WHERE e.Id={eventId} AND NOT EXISTS (SELECT 1 FROM shared.ClaimNotifications n WHERE n.EventId=e.Id)", ct);
        }
        catch (Exception e) when (e is SqlException { Number: 2601 or 2627 }) { /* Duplicate delivery is already recorded. */ }
        return true;
    }
    public async Task<IReadOnlyList<NotificationItem>> ForClaimant(Guid tenantId, Guid claimantId, CancellationToken ct)
    {
        await using var db = factory.Shared();
        return await (from n in db.ClaimNotifications.AsNoTracking() join e in db.ClaimEventOutbox.AsNoTracking() on n.EventId equals e.Id where n.TenantId == tenantId && n.RecipientId == claimantId orderby n.CreatedAt descending select new NotificationItem(n.EventId, n.ClaimId, n.ClaimReference, e.EventType, n.CreatedAt)).Take(50).ToListAsync(ct);
    }
}
