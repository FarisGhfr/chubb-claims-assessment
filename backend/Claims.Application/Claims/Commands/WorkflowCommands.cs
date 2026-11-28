using Claims.Application.Abstractions;
using Claims.Application.Contracts;
using MediatR;

namespace Claims.Application.Claims;

public sealed record CreateClaimantCommand(CurrentUser User, CreateClaimantRequest Request) : IRequest<Outcome>;
public sealed record CreateOfficerCommand(CurrentUser User, CreateOfficerRequest Request) : IRequest<Outcome>;
public sealed record SubmitClaimWorkflowCommand(CurrentUser User, SubmitClaimRequest Request) : IRequest<Outcome>;
public sealed record PerformClaimActionCommand(CurrentUser User, Guid Id, ClaimActionRequest Request) : IRequest<Outcome>;

public sealed class CreateClaimantHandler(IAccountProvisioner provisioner) : IRequestHandler<CreateClaimantCommand, Outcome>
{
    public async Task<Outcome> Handle(CreateClaimantCommand c, CancellationToken ct)
    {
        if (c.User.Role != "Admin") return Outcome.Forbidden();
        if (string.IsNullOrWhiteSpace(c.Request.Username) || c.Request.Username.Trim().Length > 200 || string.IsNullOrWhiteSpace(c.Request.Name) || c.Request.Name.Trim().Length > 200) return Outcome.Invalid("Name and username are required (maximum 200 characters).");
        var created = await provisioner.Create(c.User, c.Request.Username.Trim(), c.Request.Name.Trim(), ct);
        return created is null ? Outcome.Conflict("Username already exists in this tenant.") : Outcome.Ok(created);
    }
}
public sealed class CreateOfficerHandler(IAccountProvisioner provisioner) : IRequestHandler<CreateOfficerCommand, Outcome>
{
    public async Task<Outcome> Handle(CreateOfficerCommand c, CancellationToken ct)
    {
        if (c.User.Role != "Admin") return Outcome.Forbidden();
        if (string.IsNullOrWhiteSpace(c.Request.Username) || c.Request.Username.Trim().Length > 200) return Outcome.Invalid("Username is required (maximum 200 characters).");
        var created = await provisioner.CreateOfficer(c.User, c.Request.Username.Trim(), ct);
        return created is null ? Outcome.Conflict("Username already exists in this tenant.") : Outcome.Ok(created);
    }
}
public sealed class SubmitClaimWorkflowHandler(IClaimSubmissionSessionFactory sessions) : IRequestHandler<SubmitClaimWorkflowCommand, Outcome>
{
    public async Task<Outcome> Handle(SubmitClaimWorkflowCommand c, CancellationToken ct)
    {
        if (c.User.Role != "Claimant") return Outcome.Forbidden();
        await using var session = await sessions.Open(c.User, ct);
        try
        {
            var extension = TenantFields.Validate(session.Schema, c.Request.ExtensionData);
            var workloads = await session.OfficerWorkloads(ct);
            var assigned = workloads.OrderBy(w => w.OpenCount).ThenBy(w => w.OfficerId).Select(w => (Guid?)w.OfficerId).FirstOrDefault();
            var claim = Domain.Claim.Submit(c.User.UserId, c.Request.Type, c.Request.PolicyNumber, c.Request.IncidentDate, c.Request.Description, c.Request.EstimatedLoss, c.Request.Currency, extension, assigned);
            await session.SaveAndCommit(claim, new(claim.Id, c.User.UserId, "Submitted", null, assigned, DateTimeOffset.UtcNow), ct);
            return Outcome.Created($"/api/claims/{claim.Id}", ClaimantClaim.From(claim));
        }
        catch (ArgumentException e) { return Outcome.Invalid(e.Message); }
    }
}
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
