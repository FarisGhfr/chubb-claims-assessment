using Claims.Application.Contracts;
using Claims.Application.Notifications;

namespace Claims.Tests;

public sealed class NotificationsHandlerTests
{
    [Theory]
    [InlineData("Admin")]
    [InlineData("Officer")]
    public async Task OtherRolesCannotReadClaimantInbox(string role)
    {
        var reader = new FakeReader();
        var result = await new NotificationsHandler(reader).Handle(new(new(Guid.NewGuid(), Guid.NewGuid(), role)), default);
        Assert.Equal(OutcomeCode.Forbidden, result.Code);
        Assert.False(reader.Called);
    }
    [Fact]
    public async Task ClaimantInboxUsesAuthenticatedTenantAndUser()
    {
        var reader = new FakeReader(); var user = new CurrentUser(Guid.NewGuid(), Guid.NewGuid(), "Claimant");
        var result = await new NotificationsHandler(reader).Handle(new(user), default);
        Assert.Equal(OutcomeCode.Success, result.Code);
        Assert.Equal(user.TenantId, reader.TenantId); Assert.Equal(user.UserId, reader.UserId);
    }
    private sealed class FakeReader : INotificationReader
    {
        public bool Called { get; private set; }
        public Guid TenantId { get; private set; }
        public Guid UserId { get; private set; }
        public Task<IReadOnlyList<NotificationItem>> ForClaimant(Guid tenantId, Guid claimantId, CancellationToken ct)
        {
            Called = true; TenantId = tenantId; UserId = claimantId;
            return Task.FromResult<IReadOnlyList<NotificationItem>>([]);
        }
    }
}
