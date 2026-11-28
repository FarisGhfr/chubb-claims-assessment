using Claims.Application.Claims;
using Claims.Application.Contracts;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Claims.Api.Controllers;

[Authorize]
[Route("api/claims")]
public sealed class ClaimsController(IMediator mediator) : ApiControllerBase
{
    [HttpPost, Authorize(Roles = "Claimant")]
    public async Task<IActionResult> Submit(SubmitClaimRequest request, CancellationToken ct) => Respond(await mediator.Send(new SubmitClaimWorkflowCommand(Identity, request), ct));
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int? page, [FromQuery] int? pageSize, [FromQuery] string? status, [FromQuery] Guid? officerId, [FromQuery] bool? unassigned, [FromQuery] string? sort, CancellationToken ct) => Respond(await mediator.Send(new ListClaimsQuery(Identity, new(page, pageSize, status, officerId, unassigned, sort)), ct));
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken ct) => Respond(await mediator.Send(new ClaimDetailsQuery(Identity, id), ct));
    [HttpPost("{id:guid}/action"), Authorize(Roles = "Officer")]
    public async Task<IActionResult> Action(Guid id, ClaimActionRequest request, CancellationToken ct) => Respond(await mediator.Send(new PerformClaimActionCommand(Identity, id, request), ct));
    [HttpGet("summary"), Authorize(Roles = "Officer,Admin")]
    public async Task<IActionResult> Summary(CancellationToken ct) => Respond(await mediator.Send(new ClaimSummaryQuery(Identity), ct));
}
