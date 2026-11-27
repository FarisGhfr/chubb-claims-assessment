using System.Security.Cryptography;
using Claims.Application.Abstractions;
using Claims.Application.Contracts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Claims.Infrastructure;

public sealed class ClaimantProvisioner(TenantDbFactory factory, IPasswordHasher<AppUser> hasher) : IClaimantProvisioner
{
    public async Task<CreatedClaimant?> Create(CurrentUser officer, string username, string name, CancellationToken ct)
    {
        await using var db = await factory.Open(officer.TenantId, ct);
        var normalized = username.ToUpperInvariant();
        if (await db.Users.AnyAsync(u => u.TenantId == officer.TenantId && u.NormalizedUsername == normalized, ct)) return null;
        var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
        var id = Guid.NewGuid();
        var account = new AppUser { Id = id, TenantId = officer.TenantId, Username = username, NormalizedUsername = normalized, Role = "Claimant", IsActive = true, MustChangePassword = true };
        account.PasswordHash = hasher.HashPassword(account, password);
        db.Users.Add(account); db.Claimants.Add(new Claimant { Id = id, Name = name });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 2601 or 2627 }) { return null; }
        return new(id, username, password);
    }
}
