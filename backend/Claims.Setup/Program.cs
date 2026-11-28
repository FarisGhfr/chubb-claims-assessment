using System.Security.Cryptography;
using Claims.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var connection = Environment.GetEnvironmentVariable("CLAIMS_SETUP_CONNECTION") ?? throw new InvalidOperationException("Set CLAIMS_SETUP_CONNECTION before running setup.");
var options = new DbContextOptionsBuilder<ClaimsDbContext>().UseSqlServer(connection).Options;
await using var db = new ClaimsDbContext(options, "my");
var hasher = new PasswordHasher<AppUser>();
foreach (var tenant in await db.Tenants.OrderBy(t => t.Name).ToListAsync())
{
    var existing = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.TenantId == tenant.Id && u.NormalizedUsername == "ADMIN");
    if (existing is not null)
    {
        if (existing.Role != "Admin" || !existing.IsActive) throw new InvalidOperationException($"{tenant.Name}: username admin is unavailable or inactive; resolve it before running setup.");
        Console.WriteLine($"{tenant.Name}: admin already exists; skipped."); continue;
    }
    var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
    var user = new AppUser { Id = Guid.NewGuid(), TenantId = tenant.Id, Username = "admin", NormalizedUsername = "ADMIN", Role = "Admin", IsActive = true, MustChangePassword = true };
    user.PasswordHash = hasher.HashPassword(user, password);
    db.Users.Add(user); await db.SaveChangesAsync();
    Console.WriteLine($"{tenant.Name} ({tenant.Schema}) | Username: admin | One-time temporary password: {password}");
}
Console.WriteLine("Store these credentials securely; they will not be shown again. Each admin must change the password on first sign-in.");
