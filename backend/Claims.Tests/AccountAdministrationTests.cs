using Claims.Application.Abstractions;
using Claims.Application.Claims;
using Claims.Application.Contracts;

namespace Claims.Tests;

public sealed class AccountAdministrationTests
{
    [Theory]
    [InlineData("Officer")]
    [InlineData("Claimant")]
    public async Task OnlyAdminCanCreateClaimants(string role)
    {
        var provisioner = new FakeProvisioner();
        var result = await new CreateClaimantHandler(provisioner).Handle(new(new(Guid.NewGuid(), Guid.NewGuid(), role), new("person", "Person")), default);
        Assert.Equal(OutcomeCode.Forbidden, result.Code);
        Assert.False(provisioner.Called);
    }
    [Theory]
    [InlineData("Officer")]
    [InlineData("Claimant")]
    public async Task OnlyAdminCanCreateOfficers(string role)
    {
        var provisioner = new FakeProvisioner();
        var result = await new CreateOfficerHandler(provisioner).Handle(new(new(Guid.NewGuid(), Guid.NewGuid(), role), new("officer")), default);
        Assert.Equal(OutcomeCode.Forbidden, result.Code);
        Assert.False(provisioner.Called);
    }
    [Fact]
    public async Task AdminProvisioningUsesOwnTenant()
    {
        var user = new CurrentUser(Guid.NewGuid(), Guid.NewGuid(), "Admin");
        var provisioner = new FakeProvisioner();
        var result = await new CreateOfficerHandler(provisioner).Handle(new(user, new("officer")), default);
        Assert.Equal(OutcomeCode.Success, result.Code);
        Assert.Equal(user.TenantId, provisioner.TenantId);
    }
    private sealed class FakeProvisioner : IAccountProvisioner
    {
        public bool Called { get; private set; }
        public Guid TenantId { get; private set; }
        public Task<CreatedClaimant?> Create(CurrentUser admin, string username, string name, CancellationToken ct) { Called = true; TenantId = admin.TenantId; return Task.FromResult<CreatedClaimant?>(new(Guid.NewGuid(), username, "temporary")); }
        public Task<CreatedClaimant?> CreateOfficer(CurrentUser admin, string username, CancellationToken ct) { Called = true; TenantId = admin.TenantId; return Task.FromResult<CreatedClaimant?>(new(Guid.NewGuid(), username, "temporary")); }
    }
}
