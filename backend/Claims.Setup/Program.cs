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
    if (await db.Users.AnyAsync(u => u.TenantId == tenant.Id && u.NormalizedUsername == "OFFICER")) { Console.WriteLine($"{tenant.Name}: officer already exists; skipped."); continue; }
    var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
    var user = new AppUser { Id = Guid.NewGuid(), TenantId = tenant.Id, Username = "officer", NormalizedUsername = "OFFICER", Role = "Officer", IsActive = true, MustChangePassword = true };
    user.PasswordHash = hasher.HashPassword(user, password);
    db.Users.Add(user); await db.SaveChangesAsync();
    Console.WriteLine($"{tenant.Name} ({tenant.Schema}) | Username: officer | One-time temporary password: {password}");
}
Console.WriteLine("Store these credentials securely; they will not be shown again. Each officer must change the password on first sign-in.");
