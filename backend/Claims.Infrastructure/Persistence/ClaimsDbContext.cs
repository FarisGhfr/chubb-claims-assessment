using Claims.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Claims.Infrastructure;

public sealed class ClaimsDbContext(DbContextOptions<ClaimsDbContext> options, string schema) : DbContext(options)
{
    public string Schema { get; } = new[] { "my", "sg", "kh", "id", "ph", "th" }.Contains(schema) ? schema : throw new ArgumentException("Invalid tenant schema.");
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Claimant> Claimants => Set<Claimant>();
    public DbSet<Claim> Claims => Set<Claim>();
    public DbSet<AuditEntry> Audit => Set<AuditEntry>();
    public DbSet<ClaimEventOutbox> ClaimEventOutbox => Set<ClaimEventOutbox>();
    public DbSet<ClaimNotification> ClaimNotifications => Set<ClaimNotification>();
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => optionsBuilder.ReplaceService<IModelCacheKeyFactory, TenantModelCacheKeyFactory>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Tenant>(e => { e.ToTable("Tenants", "shared"); e.HasKey(x => x.Id); e.Property(x => x.Schema).HasMaxLength(2); e.Property(x => x.Name).HasMaxLength(100); e.HasIndex(x => x.Schema).IsUnique(); });
        b.Entity<AppUser>(e => { e.ToTable("Users", "shared"); e.HasKey(x => x.Id); e.Property(x => x.Username).HasMaxLength(200); e.Property(x => x.NormalizedUsername).HasMaxLength(200); e.Property(x => x.PasswordHash).HasMaxLength(500); e.Property(x => x.Role).HasMaxLength(30); e.HasIndex(x => new { x.TenantId, x.NormalizedUsername }).IsUnique(); });
        b.Entity<ClaimEventOutbox>(e => { e.ToTable("ClaimEventOutbox", "shared"); e.HasKey(x => x.Id); e.Property(x => x.ClaimReference).HasMaxLength(40); });
        b.Entity<ClaimNotification>(e => { e.ToTable("ClaimNotifications", "shared"); e.HasKey(x => x.EventId); e.Property(x => x.ClaimReference).HasMaxLength(40); });
        b.Entity<Claimant>(e => { e.ToTable("Claimants", Schema); e.HasKey(x => x.Id); e.Property(x => x.Name).HasMaxLength(200); });
        b.Entity<Claim>(e => { e.ToTable("Claims", Schema); e.HasKey(x => x.Id); e.Property(x => x.Reference).HasMaxLength(40); e.HasIndex(x => x.Reference).IsUnique(); e.Property(x => x.PolicyNumber).HasMaxLength(100); e.Property(x => x.Description).HasMaxLength(4000); e.Property(x => x.DecisionNote).HasMaxLength(4000); e.Property(x => x.Currency).HasMaxLength(3); e.Property(x => x.EstimatedLoss).HasPrecision(18, 2); e.Property(x => x.ApprovedAmount).HasPrecision(18, 2); e.Property(x => x.Version).IsRowVersion(); });
        b.Entity<AuditEntry>(e => { e.ToTable("ClaimAudit", Schema); e.HasKey(x => x.Id); e.Property(x => x.Action).HasMaxLength(100); e.HasIndex(x => x.ClaimId); e.HasOne<Claim>().WithMany().HasForeignKey(x => x.ClaimId); });
    }
}
public sealed class TenantModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime) => context is ClaimsDbContext tenant ? (context.GetType(), tenant.Schema, designTime) : (object)(context.GetType(), designTime);
}
