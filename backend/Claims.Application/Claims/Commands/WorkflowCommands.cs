using Claims.Application.Abstractions;
using Claims.Application.Contracts;
using MediatR;

namespace Claims.Application.Claims;

public sealed record CreateClaimantCommand(CurrentUser User, CreateClaimantRequest Request) : IRequest<Outcome>;
public sealed record SubmitClaimWorkflowCommand(CurrentUser User, SubmitClaimRequest Request) : IRequest<Outcome>;
public sealed record PerformClaimActionCommand(CurrentUser User, Guid Id, ClaimActionRequest Request) : IRequest<Outcome>;

public sealed class CreateClaimantHandler(IClaimsOperations service) : IRequestHandler<CreateClaimantCommand, Outcome> { public async Task<Outcome> Handle(CreateClaimantCommand c, CancellationToken ct) => await service.CreateClaimant(c.User, c.Request, ct); }
public sealed class SubmitClaimWorkflowHandler(IClaimsOperations service) : IRequestHandler<SubmitClaimWorkflowCommand, Outcome> { public async Task<Outcome> Handle(SubmitClaimWorkflowCommand c, CancellationToken ct) => await service.SubmitClaim(c.User, c.Request, ct); }
public sealed class PerformClaimActionHandler(IClaimActionSessionFactory sessions) : IRequestHandler<PerformClaimActionCommand, Outcome>
{
    public async Task<Outcome> Handle(PerformClaimActionCommand command, CancellationToken ct)
    {
        var user = command.User; var input = command.Request;
        if (user.Role != "Officer") return Outcome.Forbidden();
        await using var session = await sessions.Open(user, ct);
        var claim = await session.Find(command.Id, ct); if (claim is null) return Outcome.NotFound();
        byte[] version;
        try { version = Convert.FromBase64String(input.Version); }
        catch (Exception e) when (e is FormatException or ArgumentNullException) { return Outcome.Invalid("Version is required."); }
        if (!version.SequenceEqual(claim.Version)) return Outcome.Conflict("Claim changed. Reload and try again.");
        var previous = claim.AssignedOfficerId;
        try
        {
            switch (input.Action)
            {
                case "assign":
                    if (!input.OfficerId.HasValue || !await session.IsEligibleOfficer(input.OfficerId.Value, ct)) return Outcome.Invalid("Officer is not eligible.");
                    claim.Assign(input.OfficerId.Value); break;
                case "review": claim.StartReview(); break;
                case "approve": claim.Approve(input.Amount ?? 0, input.Note, user.UserId); break;
                case "reject": claim.Reject(input.Note ?? "", user.UserId); break;
                default: return Outcome.Invalid("Invalid action.");
            }
            var action = input.Action switch { "review" => "ReviewStarted", "approve" => "Approved", "reject" => "Rejected", _ => "Assigned" };
            await session.Save(claim, version, new(command.Id, user.UserId, action, previous, claim.AssignedOfficerId, DateTimeOffset.UtcNow), ct);
            return Outcome.Ok(OfficerClaim.From(claim));
        }
        catch (ClaimChangedException) { return Outcome.Conflict("Claim changed. Reload and try again."); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return Outcome.Invalid(e.Message); }
    }
}
