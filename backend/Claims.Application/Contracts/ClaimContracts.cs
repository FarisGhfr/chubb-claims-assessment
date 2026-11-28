using System.Text.Json;
using Claims.Domain;

namespace Claims.Application.Contracts;

public sealed record CurrentUser(Guid UserId, Guid TenantId, string Role);
public sealed record SubmitClaimRequest(ClaimType Type, string PolicyNumber, DateOnly IncidentDate, string Description, decimal EstimatedLoss, string Currency, JsonElement ExtensionData);
public sealed record ClaimActionRequest(string Action, string Version, Guid? OfficerId, decimal? Amount, string? Note);
public sealed record CreateClaimantRequest(string Username, string Name);
public sealed record CreateOfficerRequest(string Username);
public sealed record ClaimListFilter(int? Page, int? PageSize, string? Status, Guid? OfficerId, bool? Unassigned, string? Sort);

// Application outcomes contain no dependency on ASP.NET HTTP types.
public enum OutcomeCode { Success, Created, Invalid, NotFound, Conflict, Forbidden, Unauthorized, NoContent }
public sealed record Outcome(OutcomeCode Code, object? Value = null, string? Location = null)
{
    public static Outcome Ok(object? value = null) => new(OutcomeCode.Success, value);
    public static Outcome Created(string location, object value) => new(OutcomeCode.Created, value, location);
    public static Outcome Invalid(string message) => new(OutcomeCode.Invalid, new { error = message });
    public static Outcome NotFound() => new(OutcomeCode.NotFound);
    public static Outcome Conflict(string message) => new(OutcomeCode.Conflict, new { error = message });
    public static Outcome Forbidden() => new(OutcomeCode.Forbidden);
    public static Outcome Unauthorized() => new(OutcomeCode.Unauthorized);
    public static Outcome NoContent() => new(OutcomeCode.NoContent);
}

public sealed record ClaimantClaim(Guid Id, string Reference, ClaimType Type, string PolicyNumber, DateOnly IncidentDate, string Description, decimal EstimatedLoss, string Currency, string ExtensionData, ClaimStatus Status, DateTimeOffset SubmittedAt, decimal? ApprovedAmount, string? DecisionNote)
{
    public static ClaimantClaim From(Claim c) => new(c.Id, c.Reference, c.Type, c.PolicyNumber, c.IncidentDate, c.Description, c.EstimatedLoss, c.Currency, c.ExtensionData, c.Status, c.SubmittedAt, c.ApprovedAmount, c.DecisionNote);
}

public sealed record OfficerClaim(Guid Id, string Reference, Guid ClaimantId, ClaimType Type, string PolicyNumber, DateOnly IncidentDate, string Description, decimal EstimatedLoss, string Currency, string ExtensionData, ClaimStatus Status, Guid? AssignedOfficerId, DateTimeOffset SubmittedAt, decimal? ApprovedAmount, string? DecisionNote, Guid? DecidedBy, DateTimeOffset? DecidedAt, byte[] Version)
{
    public static OfficerClaim From(Claim c) => new(c.Id, c.Reference, c.ClaimantId, c.Type, c.PolicyNumber, c.IncidentDate, c.Description, c.EstimatedLoss, c.Currency, c.ExtensionData, c.Status, c.AssignedOfficerId, c.SubmittedAt, c.ApprovedAmount, c.DecisionNote, c.DecidedBy, c.DecidedAt, c.Version);
}
public sealed record ClaimAuditDto(Guid Id, Guid ClaimId, Guid ActorId, string Action, Guid? PreviousOfficerId, Guid? NewOfficerId, DateTimeOffset At);
