using System.Text.Json;
using Claims.Domain;
using MediatR;

namespace Claims.Application;

// The handler owns submission validation; persistence and assignment remain outside the domain.
public sealed record SubmitClaimCommand(string TenantSchema, Guid ClaimantId, ClaimType Type, string PolicyNumber, DateOnly IncidentDate, string Description, decimal EstimatedLoss, string Currency, JsonElement ExtensionData, Guid? OfficerId) : IRequest<Claim>;

public sealed class SubmitClaimHandler : IRequestHandler<SubmitClaimCommand, Claim>
{
    public Task<Claim> Handle(SubmitClaimCommand command, CancellationToken cancellationToken)
    {
        var extension = TenantFields.Validate(command.TenantSchema, command.ExtensionData);
        return Task.FromResult(Claim.Submit(command.ClaimantId, command.Type, command.PolicyNumber, command.IncidentDate, command.Description, command.EstimatedLoss, command.Currency, extension, command.OfficerId));
    }
}
