using Claims.Application.Abstractions;
using Claims.Application.Claims;
using Claims.Application.Contracts;
using Claims.Domain;

namespace Claims.Tests;

public sealed class ClaimActionHandlerTests
{
    private static Claim NewClaim() => Claim.Submit(Guid.NewGuid(), ClaimType.Motor, "POL-1", new DateOnly(2026, 1, 1), "Damage", 100m, "MYR", "{}", null);

    [Fact]
    public async Task ClaimantCannotOpenAnOfficerActionSession()
    {
        var factory = new FakeFactory(NewClaim());
        var handler = new PerformClaimActionHandler(factory);
        var result = await handler.Handle(new(new(Guid.NewGuid(), Guid.NewGuid(), "Claimant"), Guid.NewGuid(), new("review", "", null, null, null)), default);
        Assert.Equal(OutcomeCode.Forbidden, result.Code);
        Assert.False(factory.Opened);
    }

    [Fact]
    public async Task AssignmentAuditsOldAndNewOfficer()
    {
        var claim = NewClaim(); var prior = Guid.NewGuid(); var next = Guid.NewGuid(); claim.Assign(prior);
        var factory = new FakeFactory(claim); var actor = Guid.NewGuid();
        var handler = new PerformClaimActionHandler(factory);
        var result = await handler.Handle(new(new(actor, Guid.NewGuid(), "Officer"), claim.Id, new("assign", "", next, null, null)), default);
        Assert.Equal(OutcomeCode.Success, result.Code);
        Assert.Equal(next, claim.AssignedOfficerId);
        Assert.Equal(prior, factory.Audit!.PreviousOfficerId);
        Assert.Equal(next, factory.Audit.NewOfficerId);
        Assert.Equal(actor, factory.Audit.ActorId);
    }

    [Fact]
    public async Task StaleVersionDoesNotSaveChanges()
    {
        var claim = NewClaim(); var factory = new FakeFactory(claim);
        var handler = new PerformClaimActionHandler(factory);
        var result = await handler.Handle(new(new(Guid.NewGuid(), Guid.NewGuid(), "Officer"), claim.Id, new("review", "AQ==", null, null, null)), default);
        Assert.Equal(OutcomeCode.Conflict, result.Code);
        Assert.Null(factory.Audit);
        Assert.Equal(ClaimStatus.Submitted, claim.Status);
    }

    private sealed class FakeFactory(Claim claim) : IClaimActionSessionFactory, IClaimActionSession
    {
        public bool Opened { get; private set; }
        public ClaimActionAudit? Audit { get; private set; }
        public Task<IClaimActionSession> Open(CurrentUser user, CancellationToken ct) { Opened = true; return Task.FromResult<IClaimActionSession>(this); }
        public Task<Claim?> Find(Guid claimId, CancellationToken ct) => Task.FromResult<Claim?>(claim.Id == claimId ? claim : null);
        public Task<bool> IsEligibleOfficer(Guid officerId, CancellationToken ct) => Task.FromResult(true);
        public Task Save(Claim item, byte[] expectedVersion, ClaimActionAudit audit, CancellationToken ct) { Audit = audit; return Task.CompletedTask; }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
