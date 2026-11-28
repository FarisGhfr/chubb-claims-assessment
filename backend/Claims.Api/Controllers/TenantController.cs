using Claims.Application.Claims;
using Claims.Application.Contracts;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Claims.Api.Controllers;

[Authorize]
[Route("api")]
public sealed class TenantController(IMediator mediator) : ApiControllerBase
{
    [HttpGet("tenant/fields")]
    public async Task<IActionResult> Fields(CancellationToken ct) => Respond(await mediator.Send(new GetTenantFieldsQuery(Identity), ct));
    [HttpGet("officers"), Authorize(Roles = "Officer,Admin")]
    public async Task<IActionResult> Officers(CancellationToken ct) => Respond(await mediator.Send(new GetOfficersQuery(Identity), ct));
    [HttpGet("claimants"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Claimants(CancellationToken ct) => Respond(await mediator.Send(new GetClaimantsQuery(Identity), ct));
    [HttpPost("claimants"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> CreateClaimant(CreateClaimantRequest request, CancellationToken ct) => Respond(await mediator.Send(new CreateClaimantCommand(Identity, request), ct));
    [HttpPost("officers"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> CreateOfficer(CreateOfficerRequest request, CancellationToken ct) => Respond(await mediator.Send(new CreateOfficerCommand(Identity, request), ct));
}
