using Claims.Application.Abstractions;
using Claims.Application.Contracts;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Claims.Infrastructure;

public sealed class ClaimSubmissionSessionFactory(TenantDbFactory factory) : IClaimSubmissionSessionFactory
{
    public async Task<IClaimSubmissionSession> Open(CurrentUser user, CancellationToken ct)
    {
        var db = await factory.Open(user.TenantId, ct);
        try
        {
            var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var lockName = $"claims-assignment-{db.Schema}";
            await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @result int; EXEC @result = sp_getapplock @Resource = {lockName}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000; IF @result < 0 THROW 50001, 'Unable to obtain assignment lock.', 1;", ct);
            return new ClaimSubmissionSession(db, tx, user.TenantId);
        }
        catch { await db.DisposeAsync(); throw; }
    }
}
internal sealed class ClaimSubmissionSession(ClaimsDbContext db, IDbContextTransaction tx, Guid tenantId) : IClaimSubmissionSession
{
    public string Schema => db.Schema;
    public async Task<IReadOnlyList<OfficerWorkload>> OfficerWorkloads(CancellationToken ct)
    {
        var officers = await db.Users.Where(u => u.TenantId == tenantId && u.Role == "Officer" && u.IsActive).Select(u => u.Id).ToListAsync(ct);
        var counts = await db.Claims.Where(c => c.Status == ClaimStatus.Submitted || c.Status == ClaimStatus.InReview).GroupBy(c => c.AssignedOfficerId).Select(g => new { Id = g.Key, Count = g.Count() }).ToListAsync(ct);
        return officers.Select(id => new OfficerWorkload(id, counts.FirstOrDefault(c => c.Id == id)?.Count ?? 0)).ToList();
    }
    public async Task SaveAndCommit(Claim claim, ClaimActionAudit audit, CancellationToken ct)
    {
        db.Claims.Add(claim);
        db.Audit.Add(new AuditEntry { Id = Guid.NewGuid(), ClaimId = audit.ClaimId, ActorId = audit.ActorId, Action = audit.Action, PreviousOfficerId = audit.PreviousOfficerId, NewOfficerId = audit.NewOfficerId, At = audit.At });
        db.ClaimEventOutbox.Add(new ClaimEventOutbox { Id = Guid.NewGuid(), TenantId = tenantId, ClaimId = claim.Id, RecipientId = claim.ClaimantId, ClaimReference = claim.Reference, OccurredAt = audit.At });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async ValueTask DisposeAsync() { await tx.DisposeAsync(); await db.DisposeAsync(); }
}
