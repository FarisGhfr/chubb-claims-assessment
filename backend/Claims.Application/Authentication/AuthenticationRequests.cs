using Claims.Application.Contracts;
using MediatR;

namespace Claims.Application.Authentication;

public sealed record LoginRequest(string Country, string Username, string Password);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public interface IAuthenticationService
{
    Task<Outcome> Login(LoginRequest request, CancellationToken ct);
    Task<Outcome> ChangePassword(CurrentUser user, ChangePasswordRequest request, CancellationToken ct);
}
public sealed record LoginCommand(LoginRequest Request) : IRequest<Outcome>;
public sealed record ChangePasswordCommand(CurrentUser User, ChangePasswordRequest Request) : IRequest<Outcome>;
public sealed class LoginHandler(IAuthenticationService service) : IRequestHandler<LoginCommand, Outcome> { public async Task<Outcome> Handle(LoginCommand c, CancellationToken ct) => await service.Login(c.Request, ct); }
public sealed class ChangePasswordHandler(IAuthenticationService service) : IRequestHandler<ChangePasswordCommand, Outcome> { public async Task<Outcome> Handle(ChangePasswordCommand c, CancellationToken ct) => await service.ChangePassword(c.User, c.Request, ct); }
