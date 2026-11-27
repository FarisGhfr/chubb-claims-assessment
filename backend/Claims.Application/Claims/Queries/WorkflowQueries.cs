using Claims.Application.Abstractions;
using Claims.Application.Contracts;
using MediatR;

namespace Claims.Application.Claims;

public sealed record GetTenantFieldsQuery(CurrentUser User) : IRequest<Outcome>;
public sealed record GetOfficersQuery(CurrentUser User) : IRequest<Outcome>;
public sealed record ListClaimsQuery(CurrentUser User, ClaimListFilter Filter) : IRequest<Outcome>;
public sealed record ClaimDetailsQuery(CurrentUser User, Guid Id) : IRequest<Outcome>;
public sealed record ClaimSummaryQuery(CurrentUser User) : IRequest<Outcome>;

public sealed class GetTenantFieldsHandler(IClaimsOperations service) : IRequestHandler<GetTenantFieldsQuery, Outcome> { public async Task<Outcome> Handle(GetTenantFieldsQuery q, CancellationToken ct) => await service.TenantFields(q.User, ct); }
public sealed class GetOfficersHandler(IClaimsOperations service) : IRequestHandler<GetOfficersQuery, Outcome> { public async Task<Outcome> Handle(GetOfficersQuery q, CancellationToken ct) => await service.Officers(q.User, ct); }
public sealed class ListClaimsHandler(IClaimsOperations service) : IRequestHandler<ListClaimsQuery, Outcome> { public async Task<Outcome> Handle(ListClaimsQuery q, CancellationToken ct) => await service.ListClaims(q.User, q.Filter, ct); }
public sealed class ClaimDetailsHandler(IClaimsOperations service) : IRequestHandler<ClaimDetailsQuery, Outcome> { public async Task<Outcome> Handle(ClaimDetailsQuery q, CancellationToken ct) => await service.ClaimDetails(q.User, q.Id, ct); }
public sealed class ClaimSummaryHandler(IClaimsOperations service) : IRequestHandler<ClaimSummaryQuery, Outcome> { public async Task<Outcome> Handle(ClaimSummaryQuery q, CancellationToken ct) => await service.Summary(q.User, ct); }
