using Eyadty_API.Data;
using Eyadty_API.Models;
using Eyadty_API.Security;
using Eyadty_API.Services;
using Eyadty_API.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Scalar.AspNetCore;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);
if (int.TryParse(builder.Configuration["PORT"], out var port))
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

if (builder.Environment.IsDevelopment())
{
    builder.Configuration.AddUserSecrets("Eyadty_API");
    // Environment variables still take precedence over local development secrets.
    builder.Configuration.AddEnvironmentVariables();
}

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddOptions<ClinicLocationOptions>()
    .Bind(builder.Configuration.GetSection(ClinicLocationOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddScoped<IAccountTokenStore, AccountTokenStore>();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddScoped<PasswordResetService>();
builder.Services.AddScoped<EmailConfirmationService>();
builder.Services.AddHttpClient<IPasswordResetEmailSender, GmailPasswordResetEmailSender>(client =>
    client.Timeout = TimeSpan.FromSeconds(15));

builder.Services.AddHttpClient<IEmailConfirmationSender, GmailPasswordResetEmailSender>(client =>
    client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("assistant", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy("password-recovery", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
        }));
});

var postgres = DatabaseConfiguration.UsesPostgres(builder.Configuration);
if (postgres)
{
    builder.Services.AddDbContext<ApplicationDbContext, PostgresApplicationDbContext>(options =>
        options.UseNpgsql(DatabaseConfiguration.PostgresConnection(builder.Configuration)));
}
else
{
    builder.Services.AddDbContext<ApplicationDbContext>(options =>
        options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));
}

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.SignIn.RequireConfirmedEmail = true;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

var signingKey = builder.Configuration["ApiSettings:SigningKey"];

if (string.IsNullOrWhiteSpace(signingKey))
{
    throw new InvalidOperationException(
        "JWT signing key is not configured.");
}
if (!builder.Environment.IsDevelopment() &&
    (Encoding.UTF8.GetByteCount(signingKey) < 32 || signingKey.Contains("REPLACE IT", StringComparison.OrdinalIgnoreCase)))
    throw new InvalidOperationException("Configure ApiSettings:SigningKey with at least 32 random bytes.");

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme =
            JwtBearerDefaults.AuthenticationScheme;

        options.DefaultChallengeScheme =
            JwtBearerDefaults.AuthenticationScheme;

        options.DefaultForbidScheme =
            JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,

            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(signingKey)),

            ValidateIssuer = true,
            ValidIssuer = "Eyadty_API",

            ValidateAudience = true,
            ValidAudience = "Eyadty",

            ValidateLifetime = true,
            RoleClaimType = ClaimTypes.Role
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = AccountTokenValidation.ValidateAsync,
            OnChallenge = AccountTokenValidation.ChallengeAsync
        };
    });

builder.Services.AddControllers();
var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
if (builder.Environment.IsDevelopment())
    origins = origins.Concat(["http://localhost:5173", "http://127.0.0.1:5173"]).Distinct().ToArray();
if (!builder.Environment.IsDevelopment() && (origins.Length == 0 || origins.Any(origin =>
    !Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
    origin != uri.GetLeftPart(UriPartial.Authority))))
    throw new InvalidOperationException("Configure Cors:AllowedOrigins with the HTTPS frontend origin (without a trailing slash).");

if (builder.Configuration["RENDER"] == "true")
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        // Render is the public edge; the application port is reached through its proxy.
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });

builder.Services.AddCors(options =>
{
    options.AddPolicy("ReactDevelopment", policy =>
        policy.WithOrigins(origins)
            .AllowAnyHeader()
            .AllowAnyMethod());
});

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();

    options.AddOperationTransformer(
        (operation, context, cancellationToken) =>
        {
            var metadata =
                context.Description.ActionDescriptor.EndpointMetadata;

            var requiresAuthorization =
                metadata.OfType<IAuthorizeData>().Any();

            var allowsAnonymous =
                metadata.OfType<IAllowAnonymous>().Any();

            if (requiresAuthorization && !allowsAnonymous)
            {
                operation.Security ??= [];

                operation.Security.Add(new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference(
                        JwtBearerDefaults.AuthenticationScheme,
                        context.Document)] = []
                });
            }

            return Task.CompletedTask;
        });
});

var app = builder.Build();
if (postgres && builder.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    var migrationConnection = DatabaseConfiguration.PostgresConnection(builder.Configuration, migrations: true);
    if (new Npgsql.NpgsqlConnectionStringBuilder(migrationConnection).Host?.Contains("-pooler", StringComparison.OrdinalIgnoreCase) == true)
        throw new InvalidOperationException("Configure ConnectionStrings:Migrations with a direct Neon connection for migrations.");
    await using var migrationDatabase = new PostgresApplicationDbContext(
        new DbContextOptionsBuilder<PostgresApplicationDbContext>().UseNpgsql(migrationConnection).Options);
    await migrationDatabase.Database.MigrateAsync();
}
await IdentityBootstrap.InitializeAsync(app.Services, app.Configuration);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();

}

if (app.Configuration["RENDER"] == "true") app.UseForwardedHeaders();
if (app.Environment.IsDevelopment()) app.UseHttpsRedirection();

app.UseCors("ReactDevelopment");
app.UseExceptionHandler();
app.UseMiddleware<RequestCancellationMiddleware>();

app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/health/live", () => Results.Ok(new { status = "healthy" })).AllowAnonymous();
app.MapGet("/health/ready", async (ApplicationDbContext database, CancellationToken cancellationToken) =>
{
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    timeout.CancelAfter(TimeSpan.FromSeconds(5));
    try
    {
        return await database.Database.CanConnectAsync(timeout.Token)
            ? Results.Ok(new { status = "ready" })
            : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
    catch (Exception exception) when (exception is System.Data.Common.DbException or OperationCanceledException or TimeoutException)
    {
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
}).AllowAnonymous();

app.Run();

internal sealed class BearerSecuritySchemeTransformer(
    IAuthenticationSchemeProvider authenticationSchemeProvider)
    : IOpenApiDocumentTransformer
{
    public async Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        var schemes = await authenticationSchemeProvider
            .GetAllSchemesAsync();

        if (schemes.Any(s =>
            s.Name == JwtBearerDefaults.AuthenticationScheme))
        {
            document.Components ??= new OpenApiComponents();

            document.Components.SecuritySchemes ??=
                new Dictionary<string, IOpenApiSecurityScheme>();

            document.Components.SecuritySchemes[
                JwtBearerDefaults.AuthenticationScheme] =
                new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT"
                };
        }

        document.Info.Title = "Eyadty_API";
        document.Info.Version = "v1";
    }
}
