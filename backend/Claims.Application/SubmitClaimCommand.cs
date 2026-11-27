using System.Text.Json;
using Claims.Domain;
using Mediator;

namespace Claims.Application;

// The handler owns submission validation; persistence and assignment remain outside the domain.
public sealed record SubmitClaimCommand(string TenantSchema, Guid ClaimantId, ClaimType Type, string PolicyNumber, DateOnly IncidentDate, string Description, decimal EstimatedLoss, string Currency, JsonElement ExtensionData, Guid? OfficerId) : ICommand<Claim>;

public sealed class SubmitClaimHandler : ICommandHandler<SubmitClaimCommand, Claim>
{
    public ValueTask<Claim> Handle(SubmitClaimCommand command, CancellationToken cancellationToken)
    {
        var extension = TenantFields.Validate(command.TenantSchema, command.ExtensionData);
        return ValueTask.FromResult(Claim.Submit(command.ClaimantId, command.Type, command.PolicyNumber, command.IncidentDate, command.Description, command.EstimatedLoss, command.Currency, extension, command.OfficerId));
    }
}
