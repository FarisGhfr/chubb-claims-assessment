using System.Text.Json;
using Claims.Application;
using Claims.Domain;

namespace Claims.Tests;

public class ClaimRulesTests
{
    private static Claim NewClaim() => Claim.Submit(Guid.NewGuid(), ClaimType.Motor, "POL-1", new DateOnly(2026, 1, 1), "Damaged vehicle", 1000m, "MYR", "{}", null);

    [Fact] public void CannotDecideBeforeReview() => Assert.Throws<InvalidOperationException>(() => NewClaim().Approve(100, null, Guid.NewGuid()));
    [Fact] public void DecisionIsFinal() { var c = NewClaim(); c.StartReview(); c.Approve(800, "approved", Guid.NewGuid()); Assert.Equal(ClaimStatus.Approved, c.Status); Assert.Throws<InvalidOperationException>(() => c.Reject("later", Guid.NewGuid())); Assert.Throws<InvalidOperationException>(() => c.Assign(Guid.NewGuid())); }
    [Fact] public void RejectionRequiresReason() { var c = NewClaim(); c.StartReview(); Assert.Throws<ArgumentException>(() => c.Reject(" ", Guid.NewGuid())); Assert.Equal(ClaimStatus.InReview, c.Status); }
    [Fact] public void MalaysiaRequiresAdditionalFields() { using var data = JsonDocument.Parse("{\"phoneNumber\":\"+60123456789\"}"); Assert.Throws<ArgumentException>(() => TenantFields.Validate("my", data.RootElement)); }
    [Fact] public void MalaysiaExplainsMissingPhoneNumber() { using var data = JsonDocument.Parse("{\"phoneNumber\":\"\",\"incidentLocation\":\"Kuala Lumpur\"}"); var error = Assert.Throws<ArgumentException>(() => TenantFields.Validate("my", data.RootElement)); Assert.Equal("Phone number is required.", error.Message); }
    [Fact] public void OtherTenantRejectsUnknownExtensionFields() { using var data = JsonDocument.Parse("{\"phoneNumber\":\"123\"}"); Assert.Throws<ArgumentException>(() => TenantFields.Validate("sg", data.RootElement)); }
    [Fact] public void MalaysiaAcceptsConfiguredFields() { using var data = JsonDocument.Parse("{\"phoneNumber\":\"+60123456789\",\"incidentLocation\":\"Kuala Lumpur\"}"); Assert.NotEmpty(TenantFields.Validate("my", data.RootElement)); }
}
