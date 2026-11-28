using System.Security.Cryptography;
using Claims.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var connection = Environment.GetEnvironmentVariable("CLAIMS_SETUP_CONNECTION") ?? throw new InvalidOperationException("Set CLAIMS_SETUP_CONNECTION before running setup.");
var options = new DbContextOptionsBuilder<ClaimsDbContext>().UseSqlServer(connection).Options;
await using var db = new ClaimsDbContext(options, "my");
var hasher = new PasswordHasher<AppUser>();
var tenants = await db.Tenants.OrderBy(t => t.Name).ToListAsync();
var existingAccounts = await db.Users.AsNoTracking().Where(u => u.NormalizedUsername == "ADMIN").ToListAsync();
foreach (var tenant in tenants)
{
    var existing = existingAccounts.SingleOrDefault(u => u.TenantId == tenant.Id);
    if (existing is not null && (existing.Role != "Admin" || !existing.IsActive)) throw new InvalidOperationException($"{tenant.Name}: username admin is unavailable or inactive; resolve it before running setup.");
}
var created = new List<(string TenantName, string Schema, string Password)>();
await using var transaction = await db.Database.BeginTransactionAsync();
foreach (var tenant in tenants)
{
    if (existingAccounts.Any(u => u.TenantId == tenant.Id)) { Console.WriteLine($"{tenant.Name}: admin already exists; skipped."); continue; }
    var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
    var user = new AppUser { Id = Guid.NewGuid(), TenantId = tenant.Id, Username = "admin", NormalizedUsername = "ADMIN", Role = "Admin", IsActive = true, MustChangePassword = true };
    user.PasswordHash = hasher.HashPassword(user, password);
    db.Users.Add(user);
    created.Add((tenant.Name, tenant.Schema, password));
}
await db.SaveChangesAsync();
await transaction.CommitAsync();
foreach (var account in created) Console.WriteLine($"{account.TenantName} ({account.Schema}) | Username: admin | One-time temporary password: {account.Password}");
Console.WriteLine("Store these credentials securely; they will not be shown again. Each admin must change the password on first sign-in.");
