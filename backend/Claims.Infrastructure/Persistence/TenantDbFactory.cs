using Microsoft.EntityFrameworkCore;

namespace Claims.Infrastructure;

public sealed class TenantDbFactory(string connection)
{
    public ClaimsDbContext Shared() => new(new DbContextOptionsBuilder<ClaimsDbContext>().UseSqlServer(connection).Options, "my");
    public async Task<ClaimsDbContext> Open(Guid tenantId, CancellationToken ct)
    {
        var options = new DbContextOptionsBuilder<ClaimsDbContext>().UseSqlServer(connection).Options;
        await using var shared = new ClaimsDbContext(options, "my");
        var tenant = await shared.Tenants.AsNoTracking().SingleAsync(t => t.Id == tenantId, ct);
        return new ClaimsDbContext(options, tenant.Schema);
    }
}
