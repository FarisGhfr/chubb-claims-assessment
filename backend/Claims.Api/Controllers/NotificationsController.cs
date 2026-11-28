using Claims.Application.Notifications;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Claims.Api.Controllers;

[Authorize(Roles = "Claimant")]
[Route("api/notifications")]
public sealed class NotificationsController(IMediator mediator) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => Respond(await mediator.Send(new NotificationsQuery(Identity), ct));
}
