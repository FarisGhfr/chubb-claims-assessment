using Claims.Application.Contracts;
using Claims.Domain;

namespace Claims.Application.Abstractions;

public sealed record OfficerItem(Guid Id, string Username);
public sealed record ClaimantItem(Guid Id, string Username, string Name);
public sealed record ClaimPage(IReadOnlyList<Claim> Items, int Total);
public sealed record ExposureAmount(string Currency, decimal Amount);
public sealed record WorkloadSummary(int Open, int Unassigned, IReadOnlyList<ExposureAmount> Exposure);

public interface IClaimReadStore
{
    Task<string> TenantSchema(Guid tenantId, CancellationToken ct);
    Task<IReadOnlyList<OfficerItem>> Officers(Guid tenantId, CancellationToken ct);
    Task<IReadOnlyList<ClaimantItem>> Claimants(Guid tenantId, CancellationToken ct);
    // claimantId is mandatory for claimant requests; the store applies it before pagination and counting.
    Task<ClaimPage> List(Guid tenantId, Guid? claimantId, ClaimListFilter filter, int page, int size, CancellationToken ct);
    Task<Claim?> Find(Guid tenantId, Guid claimId, CancellationToken ct);
    Task<IReadOnlyList<ClaimAuditDto>> History(Guid tenantId, Guid claimId, CancellationToken ct);
    Task<WorkloadSummary> Summary(Guid tenantId, CancellationToken ct);
}
