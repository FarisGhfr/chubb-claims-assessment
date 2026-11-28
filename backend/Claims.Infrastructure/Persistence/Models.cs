namespace Claims.Infrastructure;

public sealed class Tenant { public Guid Id { get; set; } public string Name { get; set; } = ""; public string Schema { get; set; } = ""; }
public sealed class AppUser
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Username { get; set; } = "";
    public string NormalizedUsername { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = "";
    public bool MustChangePassword { get; set; }
    public int TokenVersion { get; set; }
    public bool IsActive { get; set; } = true;
}
public sealed class Claimant { public Guid Id { get; set; } public string Name { get; set; } = ""; }
public sealed class AuditEntry { public Guid Id { get; set; } public Guid ClaimId { get; set; } public Guid ActorId { get; set; } public string Action { get; set; } = ""; public Guid? PreviousOfficerId { get; set; } public Guid? NewOfficerId { get; set; } public DateTimeOffset At { get; set; } }
public sealed class ClaimEventOutbox { public Guid Id { get; set; } public Guid TenantId { get; set; } public Guid ClaimId { get; set; } public Guid RecipientId { get; set; } public string ClaimReference { get; set; } = ""; public string EventType { get; set; } = "Submitted"; public DateTimeOffset OccurredAt { get; set; } public DateTimeOffset? PublishedAt { get; set; } }
public sealed class ClaimNotification { public Guid EventId { get; set; } public Guid TenantId { get; set; } public Guid RecipientId { get; set; } public Guid ClaimId { get; set; } public string ClaimReference { get; set; } = ""; public DateTimeOffset CreatedAt { get; set; } }
