using Claims.Application.Abstractions;
using Claims.Application.Contracts;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;

namespace Claims.Infrastructure;

public sealed class ClaimReadStore(TenantDbFactory factory) : IClaimReadStore
{
    public async Task<string> TenantSchema(Guid tenantId, CancellationToken ct) { await using var db = await factory.Open(tenantId, ct); return db.Schema; }
    public async Task<IReadOnlyList<OfficerItem>> Officers(Guid tenantId, CancellationToken ct)
    {
        await using var db = await factory.Open(tenantId, ct);
        return await db.Users.AsNoTracking().Where(u => u.TenantId == tenantId && u.Role == "Officer" && u.IsActive).OrderBy(u => u.Username).Select(u => new OfficerItem(u.Id, u.Username)).ToListAsync(ct);
    }
    public async Task<IReadOnlyList<ClaimantItem>> Claimants(Guid tenantId, CancellationToken ct)
    {
        await using var db = await factory.Open(tenantId, ct);
        return await (from profile in db.Claimants.AsNoTracking() join user in db.Users.AsNoTracking() on profile.Id equals user.Id where user.TenantId == tenantId && user.Role == "Claimant" && user.IsActive orderby profile.Name select new ClaimantItem(profile.Id, user.Username, profile.Name)).ToListAsync(ct);
    }
    public async Task<ClaimPage> List(Guid tenantId, Guid? claimantId, ClaimListFilter filter, int page, int size, CancellationToken ct)
    {
        await using var db = await factory.Open(tenantId, ct);
        var query = db.Claims.AsNoTracking().AsQueryable();
        if (claimantId.HasValue) query = query.Where(c => c.ClaimantId == claimantId.Value);
        if (!string.IsNullOrEmpty(filter.Status)) { var status = Enum.Parse<ClaimStatus>(filter.Status, true); query = query.Where(c => c.Status == status); }
        if (filter.OfficerId.HasValue) query = query.Where(c => c.AssignedOfficerId == filter.OfficerId);
        if (filter.Unassigned == true) query = query.Where(c => c.AssignedOfficerId == null);
        var total = await query.CountAsync(ct);
        query = filter.Sort switch { "oldest" => query.OrderBy(c => c.SubmittedAt).ThenBy(c => c.Id), "amount" => query.OrderByDescending(c => c.EstimatedLoss).ThenBy(c => c.Id), _ => query.OrderByDescending(c => c.SubmittedAt).ThenBy(c => c.Id) };
        return new(await query.Skip((page - 1) * size).Take(size).ToListAsync(ct), total);
    }
    public async Task<Claim?> Find(Guid tenantId, Guid claimId, CancellationToken ct) { await using var db = await factory.Open(tenantId, ct); return await db.Claims.AsNoTracking().SingleOrDefaultAsync(c => c.Id == claimId, ct); }
    public async Task<IReadOnlyList<ClaimAuditDto>> History(Guid tenantId, Guid claimId, CancellationToken ct)
    {
        await using var db = await factory.Open(tenantId, ct);
        return await db.Audit.AsNoTracking().Where(a => a.ClaimId == claimId).OrderBy(a => a.At).Select(a => new ClaimAuditDto(a.Id, a.ClaimId, a.ActorId, a.Action, a.PreviousOfficerId, a.NewOfficerId, a.At)).ToListAsync(ct);
    }
    public async Task<WorkloadSummary> Summary(Guid tenantId, CancellationToken ct)
    {
        await using var db = await factory.Open(tenantId, ct);
        var open = db.Claims.AsNoTracking().Where(c => c.Status == ClaimStatus.Submitted || c.Status == ClaimStatus.InReview);
        return new(await open.CountAsync(ct), await open.CountAsync(c => c.AssignedOfficerId == null, ct), await open.GroupBy(c => c.Currency).Select(g => new ExposureAmount(g.Key, g.Sum(c => c.EstimatedLoss))).ToListAsync(ct));
    }
}
