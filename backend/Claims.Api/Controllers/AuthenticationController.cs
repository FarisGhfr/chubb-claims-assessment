using Claims.Application.Authentication;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Claims.Api.Controllers;

[Route("api/auth")]
public sealed class AuthenticationController(IMediator mediator) : ApiControllerBase
{
    [HttpPost("login"), AllowAnonymous, EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct) => Respond(await mediator.Send(new LoginCommand(request), ct));
    [HttpPost("change-password"), Authorize, EnableRateLimiting("login")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct) => Respond(await mediator.Send(new ChangePasswordCommand(Identity, request), ct));
}
