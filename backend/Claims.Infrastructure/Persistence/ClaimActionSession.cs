using Claims.Application.Abstractions;
using Claims.Application.Contracts;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;

namespace Claims.Infrastructure;

public sealed class ClaimActionSessionFactory(string connection) : IClaimActionSessionFactory
{
    public async Task<IClaimActionSession> Open(CurrentUser user, CancellationToken ct)
    {
        var options = new DbContextOptionsBuilder<ClaimsDbContext>().UseSqlServer(connection).Options;
        await using var shared = new ClaimsDbContext(options, "my");
        var tenant = await shared.Tenants.AsNoTracking().SingleAsync(t => t.Id == user.TenantId, ct);
        return new ClaimActionSession(new ClaimsDbContext(options, tenant.Schema), user.TenantId);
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
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ClaimChangedException(); }
    }
    public ValueTask DisposeAsync() => db.DisposeAsync();
}
