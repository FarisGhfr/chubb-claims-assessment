using System.IdentityModel.Tokens.Jwt;
using Claims.Application.Authentication;
using Microsoft.IdentityModel.Tokens;

namespace Claims.Infrastructure;

public sealed class JwtTokenIssuer(SymmetricSecurityKey key) : ITokenIssuer
{
    public IssuedToken Issue(IdentityAccount account)
    {
        var claims = new[] { new System.Security.Claims.Claim("sub", account.Id.ToString()), new System.Security.Claims.Claim("tenant", account.TenantId.ToString()), new System.Security.Claims.Claim("role", account.Role), new System.Security.Claims.Claim("ver", account.TokenVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)) };
        var expiry = DateTime.UtcNow.AddMinutes(15);
        var token = new JwtSecurityToken("chubb-claims-local", "chubb-claims-api", claims, expires: expiry, signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new(new JwtSecurityTokenHandler().WriteToken(token), expiry, account.MustChangePassword);
    }
}
