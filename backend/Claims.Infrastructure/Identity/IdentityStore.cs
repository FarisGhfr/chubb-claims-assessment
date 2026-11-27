using Claims.Application.Authentication;
using Microsoft.EntityFrameworkCore;

namespace Claims.Infrastructure;

public sealed class IdentityStore(TenantDbFactory factory) : IIdentityStore
{
    public async Task<IdentityAccount?> FindByLogin(string country, string normalizedUsername, CancellationToken ct)
    {
        await using var db = factory.Shared();
        return await (from user in db.Users.AsNoTracking() join tenant in db.Tenants.AsNoTracking() on user.TenantId equals tenant.Id
            where tenant.Schema == country && user.NormalizedUsername == normalizedUsername && user.IsActive
            select new IdentityAccount(user.Id, user.TenantId, user.Role, user.PasswordHash, user.MustChangePassword, user.TokenVersion)).SingleOrDefaultAsync(ct);
    }
    public async Task<IdentityAccount?> FindActive(Guid userId, Guid tenantId, CancellationToken ct)
    {
        await using var db = factory.Shared();
        return await db.Users.AsNoTracking().Where(u => u.Id == userId && u.TenantId == tenantId && u.IsActive)
            .Select(u => new IdentityAccount(u.Id, u.TenantId, u.Role, u.PasswordHash, u.MustChangePassword, u.TokenVersion)).SingleOrDefaultAsync(ct);
    }
    public async Task<bool> ChangePassword(IdentityAccount account, string newHash, CancellationToken ct)
    {
        await using var db = factory.Shared();
        var changed = await db.Users.Where(u => u.Id == account.Id && u.TenantId == account.TenantId && u.IsActive && u.TokenVersion == account.TokenVersion && u.PasswordHash == account.PasswordHash)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, newHash).SetProperty(u => u.MustChangePassword, false).SetProperty(u => u.TokenVersion, u => u.TokenVersion + 1), ct);
        return changed == 1;
    }
}
