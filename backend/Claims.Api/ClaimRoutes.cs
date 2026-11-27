using System.Security.Claims;
using System.Text.Json;
using System.Security.Cryptography;
using Claims.Application;
using Claims.Domain;
using Claims.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Mediator;

public static class ClaimRoutes
{
    public static void MapClaimRoutes(this WebApplication app, string connection)
    {
        app.MapGet("/api/tenant/fields", async (ClaimsPrincipal principal) =>
        {
            await using var db = await TenantDb(connection, principal);
            return Results.Ok(TenantFields.RequiredFor(db.Schema));
        }).RequireAuthorization();
        app.MapGet("/api/officers", async (ClaimsPrincipal principal) =>
        {
            if (!IsRole(principal, "Officer")) return Results.Forbid();
            await using var db = await TenantDb(connection, principal);
            var officers = await db.Users.AsNoTracking().Where(u => u.TenantId == TenantId(principal) && u.Role == "Officer" && u.IsActive).OrderBy(u => u.Username).Select(u => new { u.Id, u.Username }).ToListAsync();
            return Results.Ok(officers);
        }).RequireAuthorization();
        app.MapPost("/api/claimants", async (CreateClaimant input, ClaimsPrincipal principal, IPasswordHasher<AppUser> hasher) =>
        {
            if (!IsRole(principal, "Officer")) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(input.Username) || input.Username.Trim().Length > 200 || string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 200) return Results.BadRequest(new { error = "Name and username are required (maximum 200 characters)." });
            await using var db = await TenantDb(connection, principal);
            var normalized = input.Username.Trim().ToUpperInvariant();
            if (await db.Users.AnyAsync(u => u.TenantId == TenantId(principal) && u.NormalizedUsername == normalized)) return Results.Conflict(new { error = "Username already exists in this tenant." });
            var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
            var id = Guid.NewGuid();
            var user = new AppUser { Id = id, TenantId = TenantId(principal), Username = input.Username.Trim(), NormalizedUsername = normalized, Role = "Claimant", IsActive = true, MustChangePassword = true };
            user.PasswordHash = hasher.HashPassword(user, password);
            db.Users.Add(user); db.Claimants.Add(new Claimant { Id = id, Name = input.Name.Trim() });
            try { await db.SaveChangesAsync(); } catch (DbUpdateException) { return Results.Conflict(new { error = "Unable to create claimant; check whether the username already exists." }); }
            return Results.Ok(new { id, username = user.Username, temporaryPassword = password });
        }).RequireAuthorization();
        var group = app.MapGroup("/api/claims").RequireAuthorization();
        group.MapPost("/", async (SubmitClaim input, ClaimsPrincipal principal, IMediator mediator) =>
        {
            if (!IsRole(principal, "Claimant")) return Results.Forbid();
            await using var db = await TenantDb(connection, principal);
            try
            {
                // Serialise assignment within the tenant to avoid simultaneous submissions choosing stale counts.
                await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
                var lockName = $"claims-assignment-{db.Schema}";
                await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @result int; EXEC @result = sp_getapplock @Resource = {lockName}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000; IF @result < 0 THROW 50001, 'Unable to obtain assignment lock.', 1;");
                var tenantId = TenantId(principal);
                var officers = await db.Users.Where(u => u.TenantId == tenantId && u.Role == "Officer" && u.IsActive).Select(u => u.Id).OrderBy(id => id).ToListAsync();
                var counts = await db.Claims.Where(c => c.Status == ClaimStatus.Submitted || c.Status == ClaimStatus.InReview).GroupBy(c => c.AssignedOfficerId).Select(g => new { Id = g.Key, Count = g.Count() }).ToListAsync();
                Guid? officer = officers.Count == 0 ? null : officers.OrderBy(id => counts.FirstOrDefault(c => c.Id == id)?.Count ?? 0).ThenBy(id => id).First();
                var claim = await mediator.Send(new SubmitClaimCommand(db.Schema, UserId(principal), input.Type, input.PolicyNumber, input.IncidentDate, input.Description, input.EstimatedLoss, input.Currency, input.ExtensionData, officer));
                db.Claims.Add(claim);
                db.Audit.Add(Audit(claim.Id, principal, "Submitted", null, officer));
                await db.SaveChangesAsync(); await tx.CommitAsync();
                return Results.Created($"/api/claims/{claim.Id}", ClaimantClaim.From(claim));
            }
            catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }
        });
        group.MapGet("/", async (ClaimsPrincipal principal, int? page, int? pageSize, string? status, Guid? officerId, bool? unassigned, string? sort) =>
        {
            await using var db = await TenantDb(connection, principal);
            var query = db.Claims.AsNoTracking().AsQueryable();
            if (IsRole(principal, "Claimant")) query = query.Where(c => c.ClaimantId == UserId(principal));
            else if (!IsRole(principal, "Officer")) return Results.Forbid();
            if (!string.IsNullOrEmpty(status)) { if (!Enum.TryParse<ClaimStatus>(status, true, out var parsed) || !Enum.IsDefined(parsed)) return Results.BadRequest(new { error = "Invalid status." }); query = query.Where(c => c.Status == parsed); }
            if (officerId.HasValue) query = query.Where(c => c.AssignedOfficerId == officerId);
            if (unassigned == true) query = query.Where(c => c.AssignedOfficerId == null);
            var total = await query.CountAsync();
            if (sort is not (null or "oldest" or "amount" or "newest")) return Results.BadRequest(new { error = "Invalid sort." });
            query = sort switch { "oldest" => query.OrderBy(c => c.SubmittedAt).ThenBy(c => c.Id), "amount" => query.OrderByDescending(c => c.EstimatedLoss).ThenBy(c => c.Id), _ => query.OrderByDescending(c => c.SubmittedAt).ThenBy(c => c.Id) };
            var actualPage = Math.Clamp(page ?? 1, 1, 100000); var size = Math.Clamp(pageSize ?? 20, 1, 100);
            var items = await query.Skip((actualPage - 1) * size).Take(size).ToListAsync();
            object visibleItems = IsRole(principal, "Claimant") ? items.Select(ClaimantClaim.From).ToList() : items;
            return Results.Ok(new { items = visibleItems, total, page = actualPage, pageSize = size });
        });
        group.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal principal) =>
        {
            await using var db = await TenantDb(connection, principal);
            var claim = await db.Claims.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id);
            if (claim is null || (IsRole(principal, "Claimant") && claim.ClaimantId != UserId(principal))) return Results.NotFound();
            if (!IsRole(principal, "Claimant") && !IsRole(principal, "Officer")) return Results.Forbid();
            var audit = await db.Audit.AsNoTracking().Where(a => a.ClaimId == id).OrderBy(a => a.At).ToListAsync();
            object history = IsRole(principal, "Officer") ? audit : audit.Where(a => a.Action is "Submitted" or "ReviewStarted" or "Approved" or "Rejected").Select(a => new { a.Action, a.At }).ToList();
            object visibleClaim = IsRole(principal, "Claimant") ? ClaimantClaim.From(claim) : claim;
            return Results.Ok(new { claim = visibleClaim, history });
        });
        group.MapPost("/{id:guid}/action", async (Guid id, ClaimAction input, ClaimsPrincipal principal) =>
        {
            if (!IsRole(principal, "Officer")) return Results.Forbid();
            await using var db = await TenantDb(connection, principal);
            var claim = await db.Claims.SingleOrDefaultAsync(c => c.Id == id); if (claim is null) return Results.NotFound();
            byte[] version; try { version = Convert.FromBase64String(input.Version); } catch (Exception e) when (e is FormatException or ArgumentNullException) { return Results.BadRequest(new { error = "Version is required." }); }
            if (!version.SequenceEqual(claim.Version)) return Results.Conflict(new { error = "Claim changed. Reload and try again." });
            db.Entry(claim).Property(c => c.Version).OriginalValue = version;
            var previous = claim.AssignedOfficerId;
            try
            {
                switch (input.Action)
                {
                    case "assign":
                        if (!input.OfficerId.HasValue || !await db.Users.AnyAsync(u => u.Id == input.OfficerId && u.TenantId == TenantId(principal) && u.IsActive && u.Role == "Officer")) return Results.BadRequest(new { error = "Officer is not eligible." });
                        claim.Assign(input.OfficerId.Value); break;
                    case "review": claim.StartReview(); break;
                    case "approve": claim.Approve(input.Amount ?? 0, input.Note, UserId(principal)); break;
                    case "reject": claim.Reject(input.Note ?? "", UserId(principal)); break;
                    default: return Results.BadRequest(new { error = "Invalid action." });
                }
                db.Audit.Add(Audit(id, principal, input.Action switch { "review" => "ReviewStarted", "approve" => "Approved", "reject" => "Rejected", _ => "Assigned" }, previous, claim.AssignedOfficerId));
                await db.SaveChangesAsync(); return Results.Ok(claim);
            }
            catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "Claim changed. Reload and try again." }); }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return Results.BadRequest(new { error = e.Message }); }
        });
        group.MapGet("/summary", async (ClaimsPrincipal principal) =>
        {
            if (!IsRole(principal, "Officer")) return Results.Forbid();
            await using var db = await TenantDb(connection, principal);
            var open = db.Claims.AsNoTracking().Where(c => c.Status == ClaimStatus.Submitted || c.Status == ClaimStatus.InReview);
            return Results.Ok(new { open = await open.CountAsync(), unassigned = await open.CountAsync(c => c.AssignedOfficerId == null), exposure = await open.GroupBy(c => c.Currency).Select(g => new { currency = g.Key, amount = g.Sum(c => c.EstimatedLoss) }).ToListAsync() });
        });
    }
    private static bool IsRole(ClaimsPrincipal p, string role) => p.IsInRole(role);
    private static Guid UserId(ClaimsPrincipal p) => Guid.Parse(p.FindFirstValue("sub")!);
    private static Guid TenantId(ClaimsPrincipal p) => Guid.Parse(p.FindFirstValue("tenant")!);
    private static async Task<ClaimsDbContext> TenantDb(string connection, ClaimsPrincipal p)
    {
        var options = new DbContextOptionsBuilder<ClaimsDbContext>().UseSqlServer(connection).Options;
        await using var shared = new ClaimsDbContext(options, "my");
        var tenant = await shared.Tenants.AsNoTracking().SingleAsync(t => t.Id == TenantId(p));
        return new ClaimsDbContext(options, tenant.Schema);
    }
    private static AuditEntry Audit(Guid claimId, ClaimsPrincipal p, string action, Guid? previous, Guid? next) => new() { Id = Guid.NewGuid(), ClaimId = claimId, ActorId = UserId(p), Action = action, PreviousOfficerId = previous, NewOfficerId = next, At = DateTimeOffset.UtcNow };
}
public record SubmitClaim(ClaimType Type, string PolicyNumber, DateOnly IncidentDate, string Description, decimal EstimatedLoss, string Currency, JsonElement ExtensionData);
public record ClaimAction(string Action, string Version, Guid? OfficerId, decimal? Amount, string? Note);
public record CreateClaimant(string Username, string Name);
// Claimants receive their own claim data, without internal assignment, actor IDs or concurrency tokens.
public sealed record ClaimantClaim(Guid Id, string Reference, ClaimType Type, string PolicyNumber, DateOnly IncidentDate, string Description, decimal EstimatedLoss, string Currency, string ExtensionData, ClaimStatus Status, DateTimeOffset SubmittedAt, decimal? ApprovedAmount, string? DecisionNote)
{
    public static ClaimantClaim From(Claims.Domain.Claim c) => new(c.Id, c.Reference, c.Type, c.PolicyNumber, c.IncidentDate, c.Description, c.EstimatedLoss, c.Currency, c.ExtensionData, c.Status, c.SubmittedAt, c.ApprovedAmount, c.DecisionNote);
}
