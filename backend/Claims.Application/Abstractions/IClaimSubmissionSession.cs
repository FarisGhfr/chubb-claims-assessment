using Claims.Application.Contracts;
using Claims.Domain;

namespace Claims.Application.Abstractions;

public sealed record OfficerWorkload(Guid OfficerId, int OpenCount);
public interface IClaimSubmissionSession : IAsyncDisposable
{
    string Schema { get; }
    Task<IReadOnlyList<OfficerWorkload>> OfficerWorkloads(CancellationToken ct);
    Task SaveAndCommit(Claim claim, ClaimActionAudit audit, CancellationToken ct);
}
public interface IClaimSubmissionSessionFactory
{
    // Opens a transaction and serializes assignment for the tenant until committed or disposed.
    Task<IClaimSubmissionSession> Open(CurrentUser user, CancellationToken ct);
}
