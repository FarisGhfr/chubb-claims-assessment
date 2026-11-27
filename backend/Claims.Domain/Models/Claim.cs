namespace Claims.Domain;

public enum ClaimStatus { Submitted, InReview, Approved, Rejected }
public enum ClaimType { Motor, Property }

public sealed class Claim
{
    private Claim() { }
    public Guid Id { get; private set; }
    public string Reference { get; private set; } = "";
    public Guid ClaimantId { get; private set; }
    public ClaimType Type { get; private set; }
    public string PolicyNumber { get; private set; } = "";
    public DateOnly IncidentDate { get; private set; }
    public string Description { get; private set; } = "";
    public decimal EstimatedLoss { get; private set; }
    public string Currency { get; private set; } = "";
    public string ExtensionData { get; private set; } = "{}";
    public ClaimStatus Status { get; private set; }
    public Guid? AssignedOfficerId { get; private set; }
    public DateTimeOffset SubmittedAt { get; private set; }
    public decimal? ApprovedAmount { get; private set; }
    public string? DecisionNote { get; private set; }
    public Guid? DecidedBy { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public byte[] Version { get; private set; } = [];

    public static Claim Submit(Guid claimantId, ClaimType type, string policyNumber, DateOnly incidentDate, string description, decimal estimatedLoss, string currency, string extensionData, Guid? officerId)
    {
        if (claimantId == Guid.Empty || !Enum.IsDefined(type)) throw new ArgumentException("Invalid claimant or claim type.");
        if (string.IsNullOrWhiteSpace(policyNumber) || policyNumber.Length > 100 || string.IsNullOrWhiteSpace(description) || description.Length > 4000) throw new ArgumentException("Policy number and description are required and must be within length limits.");
        if (estimatedLoss <= 0 || estimatedLoss > 9999999999999999.99m || decimal.Round(estimatedLoss, 2) != estimatedLoss || string.IsNullOrEmpty(currency) || currency.Length != 3 || !currency.All(c => c is >= 'A' and <= 'Z')) throw new ArgumentException("Invalid amount or currency.");
        if (incidentDate > DateOnly.FromDateTime(DateTime.UtcNow)) throw new ArgumentException("Incident date cannot be in the future.");
        var id = Guid.NewGuid();
        return new Claim { Id = id, Reference = $"CL-{id:N}".ToUpperInvariant(), ClaimantId = claimantId, Type = type, PolicyNumber = policyNumber.Trim(), IncidentDate = incidentDate, Description = description.Trim(), EstimatedLoss = estimatedLoss, Currency = currency, ExtensionData = extensionData, Status = ClaimStatus.Submitted, AssignedOfficerId = officerId, SubmittedAt = DateTimeOffset.UtcNow };
    }

    public void Assign(Guid officerId) { EnsureOpen(); if (officerId == Guid.Empty) throw new ArgumentException("Officer required."); AssignedOfficerId = officerId; }
    public void StartReview() { if (Status != ClaimStatus.Submitted) throw new InvalidOperationException("Only submitted claims can enter review."); Status = ClaimStatus.InReview; }
    public void Approve(decimal amount, string? note, Guid officerId) { EnsureReview(); if (amount <= 0 || amount > 9999999999999999.99m || decimal.Round(amount, 2) != amount) throw new ArgumentException("A valid approved amount is required."); Status = ClaimStatus.Approved; ApprovedAmount = amount; Decide(note, officerId); }
    public void Reject(string reason, Guid officerId) { EnsureReview(); if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("A rejection reason is required."); Status = ClaimStatus.Rejected; Decide(reason.Trim(), officerId); }
    private void Decide(string? note, Guid officerId) { if (officerId == Guid.Empty || note?.Length > 4000) throw new ArgumentException("Invalid decision."); DecisionNote = note; DecidedBy = officerId; DecidedAt = DateTimeOffset.UtcNow; }
    private void EnsureOpen() { if (Status is not (ClaimStatus.Submitted or ClaimStatus.InReview)) throw new InvalidOperationException("Only open claims may be assigned."); }
    private void EnsureReview() { if (Status != ClaimStatus.InReview) throw new InvalidOperationException("Only claims in review can be decided."); }
}
