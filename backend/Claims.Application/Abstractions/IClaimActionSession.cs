using Claims.Application.Contracts;
using Claims.Domain;

namespace Claims.Application.Abstractions;

public sealed record ClaimActionAudit(Guid ClaimId, Guid ActorId, string Action, Guid? PreviousOfficerId, Guid? NewOfficerId, DateTimeOffset At);
public sealed class ClaimChangedException : Exception;

public interface IClaimActionSession : IAsyncDisposable
{
    Task<Claim?> Find(Guid claimId, CancellationToken ct);
    Task<bool> IsEligibleOfficer(Guid officerId, CancellationToken ct);
    Task Save(Claim claim, byte[] expectedVersion, ClaimActionAudit audit, CancellationToken ct);
}

public interface IClaimActionSessionFactory
{
    Task<IClaimActionSession> Open(CurrentUser user, CancellationToken ct);
}
