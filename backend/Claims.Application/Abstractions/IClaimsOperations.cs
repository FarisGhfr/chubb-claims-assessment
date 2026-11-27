using Claims.Application.Contracts;

namespace Claims.Application.Abstractions;

// Tenant and user identity originate from validated authentication, never from request bodies.
public interface IClaimsOperations
{
    Task<Outcome> TenantFields(CurrentUser user, CancellationToken ct);
    Task<Outcome> Officers(CurrentUser user, CancellationToken ct);
    Task<Outcome> CreateClaimant(CurrentUser user, CreateClaimantRequest request, CancellationToken ct);
    Task<Outcome> SubmitClaim(CurrentUser user, SubmitClaimRequest request, CancellationToken ct);
    Task<Outcome> ListClaims(CurrentUser user, ClaimListFilter filter, CancellationToken ct);
    Task<Outcome> ClaimDetails(CurrentUser user, Guid id, CancellationToken ct);
    Task<Outcome> Summary(CurrentUser user, CancellationToken ct);
}
