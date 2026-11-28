using Claims.Application.Abstractions;
using Claims.Application.Contracts;
using Claims.Domain;
using MediatR;

namespace Claims.Application.Claims;

public sealed record GetTenantFieldsQuery(CurrentUser User) : IRequest<Outcome>;
public sealed record GetOfficersQuery(CurrentUser User) : IRequest<Outcome>;
public sealed record GetClaimantsQuery(CurrentUser User) : IRequest<Outcome>;
public sealed record ListClaimsQuery(CurrentUser User, ClaimListFilter Filter) : IRequest<Outcome>;
public sealed record ClaimDetailsQuery(CurrentUser User, Guid Id) : IRequest<Outcome>;
public sealed record ClaimSummaryQuery(CurrentUser User) : IRequest<Outcome>;

public sealed class GetTenantFieldsHandler(IClaimReadStore store) : IRequestHandler<GetTenantFieldsQuery, Outcome>
{
    public async Task<Outcome> Handle(GetTenantFieldsQuery q, CancellationToken ct) => Outcome.Ok(TenantFields.RequiredFor(await store.TenantSchema(q.User.TenantId, ct)));
}
public sealed class GetOfficersHandler(IClaimReadStore store) : IRequestHandler<GetOfficersQuery, Outcome>
{
    public async Task<Outcome> Handle(GetOfficersQuery q, CancellationToken ct) => q.User.Role is "Officer" or "Admin" ? Outcome.Ok(await store.Officers(q.User.TenantId, ct)) : Outcome.Forbidden();
}
public sealed class GetClaimantsHandler(IClaimReadStore store) : IRequestHandler<GetClaimantsQuery, Outcome>
{
    public async Task<Outcome> Handle(GetClaimantsQuery q, CancellationToken ct) => q.User.Role == "Admin" ? Outcome.Ok(await store.Claimants(q.User.TenantId, ct)) : Outcome.Forbidden();
}
public sealed class ListClaimsHandler(IClaimReadStore store) : IRequestHandler<ListClaimsQuery, Outcome>
{
    public async Task<Outcome> Handle(ListClaimsQuery q, CancellationToken ct)
    {
        if (q.User.Role is not ("Claimant" or "Officer")) return Outcome.Forbidden();
        if (!string.IsNullOrEmpty(q.Filter.Status) && (!Enum.TryParse<ClaimStatus>(q.Filter.Status, true, out var status) || !Enum.IsDefined(status))) return Outcome.Invalid("Invalid status.");
        if (q.Filter.Sort is not (null or "oldest" or "amount" or "newest")) return Outcome.Invalid("Invalid sort.");
        var page = Math.Clamp(q.Filter.Page ?? 1, 1, 100000); var size = Math.Clamp(q.Filter.PageSize ?? 20, 1, 100);
        var result = await store.List(q.User.TenantId, q.User.Role == "Claimant" ? q.User.UserId : null, q.Filter, page, size, ct);
        object items = q.User.Role == "Claimant" ? result.Items.Select(ClaimantClaim.From).ToList() : result.Items.Select(OfficerClaim.From).ToList();
        return Outcome.Ok(new { items, total = result.Total, page, pageSize = size });
    }
}
public sealed class ClaimDetailsHandler(IClaimReadStore store) : IRequestHandler<ClaimDetailsQuery, Outcome>
{
    public async Task<Outcome> Handle(ClaimDetailsQuery q, CancellationToken ct)
    {
        if (q.User.Role is not ("Claimant" or "Officer")) return Outcome.Forbidden();
        var claim = await store.Find(q.User.TenantId, q.Id, ct);
        if (claim is null || (q.User.Role == "Claimant" && claim.ClaimantId != q.User.UserId)) return Outcome.NotFound();
        var audit = await store.History(q.User.TenantId, q.Id, ct);
        object history = q.User.Role == "Officer" ? audit : audit.Where(a => a.Action is "Submitted" or "ReviewStarted" or "Approved" or "Rejected").Select(a => new { a.Action, a.At }).ToList();
        object visible = q.User.Role == "Claimant" ? ClaimantClaim.From(claim) : OfficerClaim.From(claim);
        return Outcome.Ok(new { claim = visible, history });
    }
}
public sealed class ClaimSummaryHandler(IClaimReadStore store) : IRequestHandler<ClaimSummaryQuery, Outcome>
{
    public async Task<Outcome> Handle(ClaimSummaryQuery q, CancellationToken ct) => q.User.Role is "Officer" or "Admin" ? Outcome.Ok(await store.Summary(q.User.TenantId, ct)) : Outcome.Forbidden();
}
