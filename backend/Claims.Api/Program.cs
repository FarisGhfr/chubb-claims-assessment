using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Claims.Application.Abstractions;
using Claims.Application.Authentication;
using Claims.Application.Notifications;
using Claims.Api.Messaging;
using Claims.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
var connection = builder.Configuration.GetConnectionString("Claims") ?? throw new InvalidOperationException("Configure ConnectionStrings:Claims outside source control.");
var secret = builder.Configuration["Jwt:SigningKey"] ?? throw new InvalidOperationException("Configure Jwt:SigningKey outside source control.");
if (Encoding.UTF8.GetByteCount(secret) < 32) throw new InvalidOperationException("JWT signing key must be at least 32 bytes.");
var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
builder.Services.AddSingleton<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
builder.Services.AddSingleton(key);
builder.Services.AddSingleton(new TenantDbFactory(connection));
builder.Services.AddScoped<IIdentityStore, IdentityStore>();
builder.Services.AddSingleton<IPasswordSecurity, PasswordSecurity>();
builder.Services.AddSingleton<ITokenIssuer, JwtTokenIssuer>();
builder.Services.AddScoped<IClaimReadStore, ClaimReadStore>();
builder.Services.AddScoped<IClaimSubmissionSessionFactory, ClaimSubmissionSessionFactory>();
builder.Services.AddScoped<IClaimActionSessionFactory, ClaimActionSessionFactory>();
builder.Services.AddScoped<IAccountProvisioner, AccountProvisioner>();
builder.Services.AddSingleton<ClaimEventStore>();
builder.Services.AddSingleton<INotificationReader>(sp => sp.GetRequiredService<ClaimEventStore>());
builder.Services.Configure<KafkaOptions>(builder.Configuration.GetSection("Kafka"));
if (builder.Configuration.GetValue<bool>("Kafka:Enabled"))
{
    builder.Services.AddHostedService<OutboxPublisher>();
    builder.Services.AddHostedService<NotificationConsumer>();
}
builder.Services.AddControllers();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters { ValidateIssuer = true, ValidIssuer = "chubb-claims-local", ValidateAudience = true, ValidAudience = "chubb-claims-api", ValidateIssuerSigningKey = true, IssuerSigningKey = key, ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(30), NameClaimType = "sub", RoleClaimType = "role", ValidAlgorithms = [SecurityAlgorithms.HmacSha256] };
    o.Events = new JwtBearerEvents { OnTokenValidated = async ctx =>
    {
        if (!Guid.TryParse(ctx.Principal?.FindFirstValue("sub"), out var userId) || !Guid.TryParse(ctx.Principal?.FindFirstValue("tenant"), out var tenantId)) { ctx.Fail("Invalid identity."); return; }
        var identities = ctx.HttpContext.RequestServices.GetRequiredService<IIdentityStore>();
        var user = await identities.FindActive(userId, tenantId, ctx.HttpContext.RequestAborted);
        if (user is null || user.Role != ctx.Principal?.FindFirstValue("role") || user.TokenVersion.ToString(System.Globalization.CultureInfo.InvariantCulture) != ctx.Principal?.FindFirstValue("ver")) ctx.Fail("Identity is no longer active.");
        else if (user.MustChangePassword && !ctx.HttpContext.Request.Path.Equals("/api/auth/change-password", StringComparison.OrdinalIgnoreCase)) ctx.Fail("Password change required.");
    }};
});
builder.Services.AddAuthorization(options => options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddMediatR(options => options.RegisterServicesFromAssemblyContaining<Claims.Application.Claims.ListClaimsQuery>());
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
app.MapControllers();
app.Run();
