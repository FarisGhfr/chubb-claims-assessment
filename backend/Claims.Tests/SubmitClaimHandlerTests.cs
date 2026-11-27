using System.Text.Json;
using Claims.Application.Abstractions;
using Claims.Application.Claims;
using Claims.Application.Contracts;
using Claims.Domain;

namespace Claims.Tests;

public sealed class SubmitClaimHandlerTests
{
    private static SubmitClaimRequest Request(string json = "{}") => new(ClaimType.Motor, "POL-1", new DateOnly(2026, 1, 1), "Damage", 100, "MYR", JsonDocument.Parse(json).RootElement.Clone());
    private static CurrentUser Claimant() => new(Guid.NewGuid(), Guid.NewGuid(), "Claimant");

    [Fact]
    public async Task AssignsOfficerWithLeastOpenWorkAndAuditsAssignment()
    {
        var busy = Guid.NewGuid(); var free = Guid.NewGuid();
        var factory = new FakeSession("sg", [new(busy, 5), new(free, 1)]);
        var result = await new SubmitClaimWorkflowHandler(factory).Handle(new(Claimant(), Request()), default);
        Assert.Equal(OutcomeCode.Created, result.Code);
        Assert.Equal(free, factory.Saved!.AssignedOfficerId);
        Assert.Equal(free, factory.Audit!.NewOfficerId);
    }

    [Fact]
    public async Task NoOfficerLeavesClaimUnassigned()
    {
        var factory = new FakeSession("sg", []);
        var result = await new SubmitClaimWorkflowHandler(factory).Handle(new(Claimant(), Request()), default);
        Assert.Equal(OutcomeCode.Created, result.Code);
        Assert.Null(factory.Saved!.AssignedOfficerId);
    }

    [Fact]
    public async Task MalaysiaRequiresExtraFieldsBeforeSaving()
    {
        var factory = new FakeSession("my", []);
        var result = await new SubmitClaimWorkflowHandler(factory).Handle(new(Claimant(), Request()), default);
        Assert.Equal(OutcomeCode.Invalid, result.Code);
        Assert.Null(factory.Saved);
    }

    [Fact]
    public async Task OfficerCannotSubmitAsClaimant()
    {
        var factory = new FakeSession("sg", []);
        var result = await new SubmitClaimWorkflowHandler(factory).Handle(new(new(Guid.NewGuid(), Guid.NewGuid(), "Officer"), Request()), default);
        Assert.Equal(OutcomeCode.Forbidden, result.Code);
        Assert.False(factory.Opened);
    }

    private sealed class FakeSession(string schema, IReadOnlyList<OfficerWorkload> workloads) : IClaimSubmissionSessionFactory, IClaimSubmissionSession
    {
        public string Schema => schema;
        public bool Opened { get; private set; }
        public Claim? Saved { get; private set; }
        public ClaimActionAudit? Audit { get; private set; }
        public Task<IClaimSubmissionSession> Open(CurrentUser user, CancellationToken ct) { Opened = true; return Task.FromResult<IClaimSubmissionSession>(this); }
        public Task<IReadOnlyList<OfficerWorkload>> OfficerWorkloads(CancellationToken ct) => Task.FromResult(workloads);
        public Task SaveAndCommit(Claim claim, ClaimActionAudit audit, CancellationToken ct) { Saved = claim; Audit = audit; return Task.CompletedTask; }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
