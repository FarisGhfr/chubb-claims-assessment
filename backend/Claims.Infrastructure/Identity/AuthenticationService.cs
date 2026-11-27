using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using Claims.Application.Authentication;
using Claims.Application.Contracts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace Claims.Infrastructure;

public sealed class AuthenticationService(string connection, SymmetricSecurityKey key, IPasswordHasher<AppUser> hasher) : IAuthenticationService
{
    private static readonly AppUser DummyUser = new();
    private static readonly string DummyHash = new PasswordHasher<AppUser>().HashPassword(DummyUser, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

    public async Task<Outcome> Login(LoginRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Country) || string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrEmpty(request.Password) || request.Username.Length > 200 || request.Password.Length > 256) return Outcome.Unauthorized();
        await using var db = Db();
        var tenant = await db.Tenants.AsNoTracking().SingleOrDefaultAsync(t => t.Schema == request.Country.ToLowerInvariant(), ct);
        var normalized = request.Username.Trim().ToUpperInvariant();
        var user = tenant is null ? null : await db.Users.SingleOrDefaultAsync(u => u.TenantId == tenant.Id && u.NormalizedUsername == normalized && u.IsActive, ct);
        var verification = hasher.VerifyHashedPassword(user ?? DummyUser, user?.PasswordHash ?? DummyHash, request.Password);
        if (tenant is null || user is null || verification == PasswordVerificationResult.Failed) return Outcome.Unauthorized();
        var claims = new[] { new System.Security.Claims.Claim("sub", user.Id.ToString()), new System.Security.Claims.Claim("tenant", tenant.Id.ToString()), new System.Security.Claims.Claim("role", user.Role), new System.Security.Claims.Claim("ver", user.TokenVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)) };
        var expiry = DateTime.UtcNow.AddMinutes(15);
        var token = new JwtSecurityToken("chubb-claims-local", "chubb-claims-api", claims, expires: expiry, signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return Outcome.Ok(new { accessToken = new JwtSecurityTokenHandler().WriteToken(token), expiresAt = expiry, mustChangePassword = user.MustChangePassword });
    }

    public async Task<Outcome> ChangePassword(CurrentUser identity, ChangePasswordRequest request, CancellationToken ct)
    {
        if (request.NewPassword is null || request.NewPassword.Length is < 12 or > 256) return Outcome.Invalid("New password must be 12–256 characters.");
        await using var db = Db();
        var user = await db.Users.SingleAsync(u => u.Id == identity.UserId && u.TenantId == identity.TenantId && u.IsActive, ct);
        if (string.IsNullOrEmpty(request.CurrentPassword) || hasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword) == PasswordVerificationResult.Failed) return Outcome.Unauthorized();
        if (request.NewPassword == request.CurrentPassword) return Outcome.Invalid("Choose a different password.");
        user.PasswordHash = hasher.HashPassword(user, request.NewPassword);
        user.MustChangePassword = false; user.TokenVersion++;
        await db.SaveChangesAsync(ct);
        return Outcome.NoContent();
    }

    private ClaimsDbContext Db() => new(new DbContextOptionsBuilder<ClaimsDbContext>().UseSqlServer(connection).Options, "my");
}
