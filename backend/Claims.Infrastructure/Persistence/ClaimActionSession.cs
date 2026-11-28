using Claims.Application.Abstractions;
using Claims.Application.Contracts;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;

namespace Claims.Infrastructure;

public sealed class ClaimActionSessionFactory(TenantDbFactory factory) : IClaimActionSessionFactory
{
    public async Task<IClaimActionSession> Open(CurrentUser user, CancellationToken ct)
    {
        return new ClaimActionSession(await factory.Open(user.TenantId, ct), user.TenantId);
    }
}

internal sealed class ClaimActionSession(ClaimsDbContext db, Guid tenantId) : IClaimActionSession
{
    public Task<Claim?> Find(Guid claimId, CancellationToken ct) => db.Claims.SingleOrDefaultAsync(c => c.Id == claimId, ct);
    public Task<bool> IsEligibleOfficer(Guid officerId, CancellationToken ct) => db.Users.AnyAsync(u => u.Id == officerId && u.TenantId == tenantId && u.IsActive && u.Role == "Officer", ct);
    public async Task Save(Claim claim, byte[] expectedVersion, ClaimActionAudit audit, CancellationToken ct)
    {
        db.Entry(claim).Property(c => c.Version).OriginalValue = expectedVersion;
        db.Audit.Add(new AuditEntry { Id = Guid.NewGuid(), ClaimId = audit.ClaimId, ActorId = audit.ActorId, Action = audit.Action, PreviousOfficerId = audit.PreviousOfficerId, NewOfficerId = audit.NewOfficerId, At = audit.At });
        if (audit.Action is "Approved" or "Rejected")
            db.ClaimEventOutbox.Add(new ClaimEventOutbox { Id = Guid.NewGuid(), TenantId = tenantId, ClaimId = claim.Id, RecipientId = claim.ClaimantId, ClaimReference = claim.Reference, EventType = audit.Action, OccurredAt = audit.At });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ClaimChangedException(); }
    }
    public ValueTask DisposeAsync() => db.DisposeAsync();
}
