using Claims.Application.Contracts;
using MediatR;

namespace Claims.Application.Notifications;

public sealed record NotificationItem(Guid EventId, Guid ClaimId, string ClaimReference, string EventType, DateTimeOffset CreatedAt);
public interface INotificationReader
{
    Task<IReadOnlyList<NotificationItem>> ForClaimant(Guid tenantId, Guid claimantId, CancellationToken ct);
}
public sealed record NotificationsQuery(CurrentUser User) : IRequest<Outcome>;
public sealed class NotificationsHandler(INotificationReader reader) : IRequestHandler<NotificationsQuery, Outcome>
{
    public async Task<Outcome> Handle(NotificationsQuery query, CancellationToken ct)
        => query.User.Role == "Claimant" ? Outcome.Ok(await reader.ForClaimant(query.User.TenantId, query.User.UserId, ct)) : Outcome.Forbidden();
}
