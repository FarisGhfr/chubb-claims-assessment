using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using System.Security.Cryptography;
using Claims.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
var connection = builder.Configuration.GetConnectionString("Claims") ?? throw new InvalidOperationException("Configure ConnectionStrings:Claims outside source control.");
var secret = builder.Configuration["Jwt:SigningKey"] ?? throw new InvalidOperationException("Configure Jwt:SigningKey outside source control.");
if (Encoding.UTF8.GetByteCount(secret) < 32) throw new InvalidOperationException("JWT signing key must be at least 32 bytes.");
var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
var dummyUser = new AppUser();
var dummyHash = new PasswordHasher<AppUser>().HashPassword(dummyUser, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
builder.Services.AddSingleton<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters { ValidateIssuer = true, ValidIssuer = "chubb-claims-local", ValidateAudience = true, ValidAudience = "chubb-claims-api", ValidateIssuerSigningKey = true, IssuerSigningKey = key, ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(30), NameClaimType = "sub", RoleClaimType = "role", ValidAlgorithms = [SecurityAlgorithms.HmacSha256] };
    o.Events = new JwtBearerEvents { OnTokenValidated = async ctx =>
    {
        if (!Guid.TryParse(ctx.Principal?.FindFirstValue("sub"), out var userId) || !Guid.TryParse(ctx.Principal?.FindFirstValue("tenant"), out var tenantId)) { ctx.Fail("Invalid identity."); return; }
        await using var db = CreateDb(connection, "my");
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId && u.IsActive);
        if (user is null || user.Role != ctx.Principal?.FindFirstValue("role") || user.TokenVersion.ToString(System.Globalization.CultureInfo.InvariantCulture) != ctx.Principal?.FindFirstValue("ver")) ctx.Fail("Identity is no longer active.");
        else if (user.MustChangePassword && !ctx.HttpContext.Request.Path.Equals("/api/auth/change-password", StringComparison.OrdinalIgnoreCase)) ctx.Fail("Password change required.");
    }};
});
builder.Services.AddAuthorization(options => options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddMediator();
builder.Services.AddOpenApi();
builder.Services.AddCors(o => o.AddPolicy("development-ui", p => p.WithOrigins("http://localhost:4200").AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddRateLimiter(o => { o.RejectionStatusCode = 429; o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })); o.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })); });
var app = builder.Build();
if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();
app.UseExceptionHandler(handler => handler.Run(async c => { c.Response.StatusCode = 500; await c.Response.WriteAsJsonAsync(new { error = "An unexpected error occurred." }); }));
app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    if (context.Request.Path.StartsWithSegments("/api")) context.Response.Headers.CacheControl = "no-store";
    await next();
});
app.UseRateLimiter();
if (app.Environment.IsDevelopment()) app.UseCors("development-ui");
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapPost("/api/auth/login", async (Login request, IPasswordHasher<AppUser> hasher) =>
{
    if (string.IsNullOrWhiteSpace(request.Country) || string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrEmpty(request.Password) || request.Username.Length > 200 || request.Password.Length > 256) return Results.Unauthorized();
    await using var db = CreateDb(connection, "my");
    var tenant = await db.Tenants.AsNoTracking().SingleOrDefaultAsync(t => t.Schema == request.Country.ToLowerInvariant());
    var normalized = request.Username.Trim().ToUpperInvariant();
    var user = tenant is null ? null : await db.Users.SingleOrDefaultAsync(u => u.TenantId == tenant.Id && u.NormalizedUsername == normalized && u.IsActive);
    // Perform a password-hash verification for unknown users as well, reducing a timing signal.
    var verification = hasher.VerifyHashedPassword(user ?? dummyUser, user?.PasswordHash ?? dummyHash, request.Password);
    if (tenant is null || user is null || verification == PasswordVerificationResult.Failed) return Results.Unauthorized();
    var claims = new[] { new System.Security.Claims.Claim("sub", user.Id.ToString()), new System.Security.Claims.Claim("tenant", tenant.Id.ToString()), new System.Security.Claims.Claim("role", user.Role), new System.Security.Claims.Claim("ver", user.TokenVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)) };
    var expiry = DateTime.UtcNow.AddMinutes(15);
    var token = new JwtSecurityToken("chubb-claims-local", "chubb-claims-api", claims, expires: expiry, signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
    return Results.Ok(new { accessToken = new JwtSecurityTokenHandler().WriteToken(token), expiresAt = expiry, mustChangePassword = user.MustChangePassword });
}).AllowAnonymous().RequireRateLimiting("login");
app.MapPost("/api/auth/change-password", async (ChangePassword request, ClaimsPrincipal principal, IPasswordHasher<AppUser> hasher) =>
{
    if (request.NewPassword is null || request.NewPassword.Length is < 12 or > 256) return Results.BadRequest(new { error = "New password must be 12–256 characters." });
    await using var db = CreateDb(connection, "my");
    var id = Guid.Parse(principal.FindFirstValue("sub")!);
    var user = await db.Users.SingleAsync(u => u.Id == id);
    if (string.IsNullOrEmpty(request.CurrentPassword) || hasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword) == PasswordVerificationResult.Failed) return Results.Unauthorized();
    if (request.NewPassword == request.CurrentPassword) return Results.BadRequest(new { error = "Choose a different password." });
    user.PasswordHash = hasher.HashPassword(user, request.NewPassword);
    user.MustChangePassword = false;
    user.TokenVersion++;
    await db.SaveChangesAsync();
    return Results.NoContent();
}).RequireAuthorization().RequireRateLimiting("login");
app.MapClaimRoutes(connection);
app.Run();

static ClaimsDbContext CreateDb(string connection, string schema) => new(new DbContextOptionsBuilder<ClaimsDbContext>().UseSqlServer(connection).Options, schema);
record Login(string Country, string Username, string Password);
record ChangePassword(string CurrentPassword, string NewPassword);
