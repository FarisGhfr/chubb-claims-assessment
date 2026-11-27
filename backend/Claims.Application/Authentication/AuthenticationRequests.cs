using Claims.Application.Contracts;
using MediatR;

namespace Claims.Application.Authentication;

public sealed record LoginRequest(string Country, string Username, string Password);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record IdentityAccount(Guid Id, Guid TenantId, string Role, string PasswordHash, bool MustChangePassword, int TokenVersion);
public sealed record IssuedToken(string AccessToken, DateTime ExpiresAt, bool MustChangePassword);
public interface IIdentityStore
{
    Task<IdentityAccount?> FindByLogin(string country, string normalizedUsername, CancellationToken ct);
    Task<IdentityAccount?> FindActive(Guid userId, Guid tenantId, CancellationToken ct);
    Task<bool> ChangePassword(IdentityAccount account, string newHash, CancellationToken ct);
}
public interface IPasswordSecurity
{
    // Must also perform a hash verification when the account does not exist.
    bool Verify(IdentityAccount? account, string password);
    string Hash(IdentityAccount account, string password);
}
public interface ITokenIssuer { IssuedToken Issue(IdentityAccount account); }
public sealed record LoginCommand(LoginRequest Request) : IRequest<Outcome>;
public sealed record ChangePasswordCommand(CurrentUser User, ChangePasswordRequest Request) : IRequest<Outcome>;

public sealed class LoginHandler(IIdentityStore identities, IPasswordSecurity passwords, ITokenIssuer tokens) : IRequestHandler<LoginCommand, Outcome>
{
    public async Task<Outcome> Handle(LoginCommand command, CancellationToken ct)
    {
        var request = command.Request;
        if (string.IsNullOrWhiteSpace(request.Country) || string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrEmpty(request.Password) || request.Username.Length > 200 || request.Password.Length > 256) return Outcome.Unauthorized();
        var account = await identities.FindByLogin(request.Country.ToLowerInvariant(), request.Username.Trim().ToUpperInvariant(), ct);
        var valid = passwords.Verify(account, request.Password);
        return account is null || !valid ? Outcome.Unauthorized() : Outcome.Ok(tokens.Issue(account));
    }
}
public sealed class ChangePasswordHandler(IIdentityStore identities, IPasswordSecurity passwords) : IRequestHandler<ChangePasswordCommand, Outcome>
{
    public async Task<Outcome> Handle(ChangePasswordCommand command, CancellationToken ct)
    {
        var request = command.Request;
        if (request.NewPassword is null || request.NewPassword.Length is < 12 or > 256) return Outcome.Invalid("New password must be 12–256 characters.");
        var account = await identities.FindActive(command.User.UserId, command.User.TenantId, ct);
        if (account is null || string.IsNullOrEmpty(request.CurrentPassword) || !passwords.Verify(account, request.CurrentPassword)) return Outcome.Unauthorized();
        if (request.NewPassword == request.CurrentPassword) return Outcome.Invalid("Choose a different password.");
        var newHash = passwords.Hash(account, request.NewPassword);
        return await identities.ChangePassword(account, newHash, ct) ? Outcome.NoContent() : Outcome.Conflict("Account changed. Sign in again.");
    }
}
