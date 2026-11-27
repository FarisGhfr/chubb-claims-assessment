using System.Security.Cryptography;
using Claims.Application;
using Claims.Application.Abstractions;
using Claims.Application.Contracts;
using Claims.Domain;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Claims.Infrastructure;

public sealed class ClaimsOperations(string connection, IPasswordHasher<AppUser> hasher, IMediator mediator) : IClaimsOperations
{
    public async Task<Outcome> TenantFields(CurrentUser user, CancellationToken ct)
    {
        await using var db = await TenantDb(user, ct);
        return Outcome.Ok(Application.TenantFields.RequiredFor(db.Schema));
    }

    public async Task<Outcome> Officers(CurrentUser user, CancellationToken ct)
    {
        if (user.Role != "Officer") return Outcome.Forbidden();
        await using var db = await TenantDb(user, ct);
        return Outcome.Ok(await db.Users.AsNoTracking().Where(u => u.TenantId == user.TenantId && u.Role == "Officer" && u.IsActive).OrderBy(u => u.Username).Select(u => new { u.Id, u.Username }).ToListAsync(ct));
    }

    public async Task<Outcome> CreateClaimant(CurrentUser user, CreateClaimantRequest input, CancellationToken ct)
    {
        if (user.Role != "Officer") return Outcome.Forbidden();
        if (string.IsNullOrWhiteSpace(input.Username) || input.Username.Trim().Length > 200 || string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 200) return Outcome.Invalid("Name and username are required (maximum 200 characters).");
        await using var db = await TenantDb(user, ct);
        var normalized = input.Username.Trim().ToUpperInvariant();
        if (await db.Users.AnyAsync(u => u.TenantId == user.TenantId && u.NormalizedUsername == normalized, ct)) return Outcome.Conflict("Username already exists in this tenant.");
        var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
        var id = Guid.NewGuid();
        var account = new AppUser { Id = id, TenantId = user.TenantId, Username = input.Username.Trim(), NormalizedUsername = normalized, Role = "Claimant", IsActive = true, MustChangePassword = true };
        account.PasswordHash = hasher.HashPassword(account, password);
        db.Users.Add(account); db.Claimants.Add(new Claimant { Id = id, Name = input.Name.Trim() });
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateException) { return Outcome.Conflict("Unable to create claimant; check whether the username already exists."); }
        return Outcome.Ok(new { id, username = account.Username, temporaryPassword = password });
    }

    public async Task<Outcome> SubmitClaim(CurrentUser user, SubmitClaimRequest input, CancellationToken ct)
    {
        if (user.Role != "Claimant") return Outcome.Forbidden();
        await using var db = await TenantDb(user, ct);
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var lockName = $"claims-assignment-{db.Schema}";
            await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @result int; EXEC @result = sp_getapplock @Resource = {lockName}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000; IF @result < 0 THROW 50001, 'Unable to obtain assignment lock.', 1;", ct);
            var officers = await db.Users.Where(u => u.TenantId == user.TenantId && u.Role == "Officer" && u.IsActive).Select(u => u.Id).OrderBy(id => id).ToListAsync(ct);
            var counts = await db.Claims.Where(c => c.Status == ClaimStatus.Submitted || c.Status == ClaimStatus.InReview).GroupBy(c => c.AssignedOfficerId).Select(g => new { Id = g.Key, Count = g.Count() }).ToListAsync(ct);
            Guid? officer = officers.Count == 0 ? null : officers.OrderBy(id => counts.FirstOrDefault(c => c.Id == id)?.Count ?? 0).ThenBy(id => id).First();
            var claim = await mediator.Send(new SubmitClaimCommand(db.Schema, user.UserId, input.Type, input.PolicyNumber, input.IncidentDate, input.Description, input.EstimatedLoss, input.Currency, input.ExtensionData, officer), ct);
            db.Claims.Add(claim); db.Audit.Add(Audit(claim.Id, user, "Submitted", null, officer));
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return Outcome.Created($"/api/claims/{claim.Id}", ClaimantClaim.From(claim));
        }
        catch (ArgumentException e) { return Outcome.Invalid(e.Message); }
    }

    public async Task<Outcome> ListClaims(CurrentUser user, ClaimListFilter filter, CancellationToken ct)
    {
        await using var db = await TenantDb(user, ct);
        var query = db.Claims.AsNoTracking().AsQueryable();
        if (user.Role == "Claimant") query = query.Where(c => c.ClaimantId == user.UserId);
        else if (user.Role != "Officer") return Outcome.Forbidden();
        if (!string.IsNullOrEmpty(filter.Status)) { if (!Enum.TryParse<ClaimStatus>(filter.Status, true, out var parsed) || !Enum.IsDefined(parsed)) return Outcome.Invalid("Invalid status."); query = query.Where(c => c.Status == parsed); }
        if (filter.OfficerId.HasValue) query = query.Where(c => c.AssignedOfficerId == filter.OfficerId);
        if (filter.Unassigned == true) query = query.Where(c => c.AssignedOfficerId == null);
        var total = await query.CountAsync(ct);
        if (filter.Sort is not (null or "oldest" or "amount" or "newest")) return Outcome.Invalid("Invalid sort.");
        query = filter.Sort switch { "oldest" => query.OrderBy(c => c.SubmittedAt).ThenBy(c => c.Id), "amount" => query.OrderByDescending(c => c.EstimatedLoss).ThenBy(c => c.Id), _ => query.OrderByDescending(c => c.SubmittedAt).ThenBy(c => c.Id) };
        var page = Math.Clamp(filter.Page ?? 1, 1, 100000); var size = Math.Clamp(filter.PageSize ?? 20, 1, 100);
        var items = await query.Skip((page - 1) * size).Take(size).ToListAsync(ct);
        object visibleItems = user.Role == "Claimant" ? items.Select(ClaimantClaim.From).ToList() : items.Select(OfficerClaim.From).ToList();
        return Outcome.Ok(new { items = visibleItems, total, page, pageSize = size });
    }

    public async Task<Outcome> ClaimDetails(CurrentUser user, Guid id, CancellationToken ct)
    {
        await using var db = await TenantDb(user, ct);
        var claim = await db.Claims.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        if (claim is null || (user.Role == "Claimant" && claim.ClaimantId != user.UserId)) return Outcome.NotFound();
        if (user.Role is not ("Claimant" or "Officer")) return Outcome.Forbidden();
        var audit = await db.Audit.AsNoTracking().Where(a => a.ClaimId == id).OrderBy(a => a.At).ToListAsync(ct);
        object history = user.Role == "Officer" ? audit.Select(a => new ClaimAuditDto(a.Id, a.ClaimId, a.ActorId, a.Action, a.PreviousOfficerId, a.NewOfficerId, a.At)).ToList() : audit.Where(a => a.Action is "Submitted" or "ReviewStarted" or "Approved" or "Rejected").Select(a => new { a.Action, a.At }).ToList();
        object visibleClaim = user.Role == "Claimant" ? ClaimantClaim.From(claim) : OfficerClaim.From(claim);
        return Outcome.Ok(new { claim = visibleClaim, history });
    }

    public async Task<Outcome> Summary(CurrentUser user, CancellationToken ct)
    {
        if (user.Role != "Officer") return Outcome.Forbidden();
        await using var db = await TenantDb(user, ct);
        var open = db.Claims.AsNoTracking().Where(c => c.Status == ClaimStatus.Submitted || c.Status == ClaimStatus.InReview);
        return Outcome.Ok(new { open = await open.CountAsync(ct), unassigned = await open.CountAsync(c => c.AssignedOfficerId == null, ct), exposure = await open.GroupBy(c => c.Currency).Select(g => new { currency = g.Key, amount = g.Sum(c => c.EstimatedLoss) }).ToListAsync(ct) });
    }

    private async Task<ClaimsDbContext> TenantDb(CurrentUser user, CancellationToken ct)
    {
        var options = new DbContextOptionsBuilder<ClaimsDbContext>().UseSqlServer(connection).Options;
        await using var shared = new ClaimsDbContext(options, "my");
        var tenant = await shared.Tenants.AsNoTracking().SingleAsync(t => t.Id == user.TenantId, ct);
        return new ClaimsDbContext(options, tenant.Schema);
    }
    private static AuditEntry Audit(Guid claimId, CurrentUser user, string action, Guid? previous, Guid? next) => new() { Id = Guid.NewGuid(), ClaimId = claimId, ActorId = user.UserId, Action = action, PreviousOfficerId = previous, NewOfficerId = next, At = DateTimeOffset.UtcNow };
}
