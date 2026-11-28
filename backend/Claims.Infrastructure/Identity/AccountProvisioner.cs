using System.Security.Cryptography;
using Claims.Application.Abstractions;
using Claims.Application.Contracts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Claims.Infrastructure;

public sealed class AccountProvisioner(TenantDbFactory factory, IPasswordHasher<AppUser> hasher) : IAccountProvisioner
{
    public async Task<CreatedClaimant?> Create(CurrentUser officer, string username, string name, CancellationToken ct)
        => await CreateAccount(officer, username, name, "Claimant", ct);

    public async Task<CreatedClaimant?> CreateOfficer(CurrentUser admin, string username, CancellationToken ct)
        => await CreateAccount(admin, username, "", "Officer", ct);

    private async Task<CreatedClaimant?> CreateAccount(CurrentUser officer, string username, string name, string role, CancellationToken ct)
    {
        await using var db = await factory.Open(officer.TenantId, ct);
        var normalized = username.ToUpperInvariant();
        if (await db.Users.AnyAsync(u => u.TenantId == officer.TenantId && u.NormalizedUsername == normalized, ct)) return null;
        var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
        var id = Guid.NewGuid();
        var account = new AppUser { Id = id, TenantId = officer.TenantId, Username = username, NormalizedUsername = normalized, Role = role, IsActive = true, MustChangePassword = true };
        account.PasswordHash = hasher.HashPassword(account, password);
        db.Users.Add(account); if (role == "Claimant") db.Claimants.Add(new Claimant { Id = id, Name = name });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 2601 or 2627 }) { return null; }
        return new(id, username, password);
    }
}
