using System.Collections.Concurrent;
using System.Data.Common;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Eyadty_API.Infrastructure;
using Eyadty_API.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

if (args.Contains("--expired-appointments"))
{
    await ExpiredAppointmentChecks.RunAsync();
    return;
}
if (args.Contains("--assistant"))
{
    await AssistantChecks.RunAsync();
    return;
}
if (args.Contains("--ratings"))
{
    await RatingChecks.RunAsync();
    return;
}
if (args.Contains("--location"))
{
    await ClinicLocationChecks.RunAsync();
    return;
}
if (args.Contains("--postgres"))
{
    await PostgresChecks.RunAsync();
    return;
}
if (args.Contains("--providers"))
{
    await DeploymentConfigurationChecks.RunAsync();
    return;
}

// These checks use an isolated HTTP server and a synthetic account store: no SQL, email, or real accounts.
const string secret = "Regression-only-signing-key-not-for-production-12345678901234567890";
const string sensitive = "PRIVATE SQL connection details and StackTrace must not reach the browser";
var store = new SyntheticAccounts();
var logs = new CapturedLogs();
var completed = new ConcurrentDictionary<string, TaskCompletionSource<int>>();
var builder = WebApplication.CreateSlimBuilder();
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Logging.ClearProviders();
builder.Logging.AddProvider(logs);
builder.Services.AddSingleton<IAccountTokenStore>(store);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddAuthorization();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
        ValidateIssuer = true, ValidIssuer = "RegressionChecks",
        ValidateAudience = true, ValidAudience = "RegressionClient",
        ValidateLifetime = true, ClockSkew = TimeSpan.Zero,
        RoleClaimType = ClaimTypes.Role
    };
    options.Events = new JwtBearerEvents
    {
        OnTokenValidated = AccountTokenValidation.ValidateAsync,
        OnChallenge = AccountTokenValidation.ChallengeAsync
    };
});
await using var app = builder.Build();
app.Use(async (context, next) =>
{
    try { await next(context); }
    finally
    {
        var name = context.Request.Headers["X-Regression-Case"].ToString();
        if (name.Length > 0)
            completed.GetOrAdd(name, _ => new(TaskCreationOptions.RunContinuationsAsynchronously))
                .TrySetResult(context.Response.StatusCode);
    }
});
app.UseExceptionHandler();
app.UseMiddleware<RequestCancellationMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
var privateCalls = 0;
app.MapGet("/admin", () => { Interlocked.Increment(ref privateCalls); return Results.Ok(new { role = "Admin" }); })
    .RequireAuthorization(policy => policy.RequireRole("Admin"));
app.MapGet("/public", () => Results.Ok(new { available = true }));
app.MapGet("/database-error", () => Task.FromException<IResult>(new SyntheticSqlException(sensitive)));
app.MapGet("/unexpected-error", () => Task.FromException<IResult>(new InvalidOperationException(sensitive)));
app.MapGet("/bad-request", () => Task.FromException<IResult>(new BadHttpRequestException(sensitive, 400)));
var queryStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
app.MapGet("/cancelled-appointments", async (HttpContext context) =>
{
    queryStarted.TrySetResult();
    try { await Task.Delay(Timeout.Infinite, context.RequestAborted); }
    catch (OperationCanceledException) { throw new SyntheticSqlException(sensitive); }
    return Results.Ok();
});
await app.StartAsync();
var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
using var client = new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(10) };
var passed = 0;

string Token(string? id, string role = "Admin", string? version = "0", bool expired = false, bool wrongKey = false)
{
    var claims = new List<Claim> { new(ClaimTypes.Role, role) };
    if (id is not null) claims.Add(new(ClaimTypes.NameIdentifier, id));
    if (version is not null) claims.Add(new("token_version", version));
    return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
        "RegressionChecks", "RegressionClient", claims,
        DateTime.UtcNow.AddMinutes(-10), DateTime.UtcNow.AddMinutes(expired ? -1 : 5),
        new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(wrongKey ? new string('x', 64) : secret)),
            SecurityAlgorithms.HmacSha256)));
}

async Task Check(string name, string path, HttpStatusCode expected, string? token = null, bool safeProblem = false)
{
    using var request = new HttpRequestMessage(HttpMethod.Get, path);
    if (token is not null) request.Headers.Authorization = new("Bearer", token);
    using var response = await client.SendAsync(request);
    var body = await response.Content.ReadAsStringAsync();
    if (response.StatusCode != expected) throw new Exception($"{name}: expected {(int)expected}, got {(int)response.StatusCode}.");
    if (safeProblem)
    {
        using var json = JsonDocument.Parse(body);
        if (body.Contains(sensitive) || body.Contains("SyntheticSqlException") || body.Contains("System.InvalidOperationException"))
            throw new Exception($"{name}: technical details leaked.");
        if (json.RootElement.GetProperty("status").GetInt32() != (int)expected ||
            string.IsNullOrWhiteSpace(json.RootElement.GetProperty("traceId").GetString()))
            throw new Exception($"{name}: invalid safe error response.");
        if (expected == HttpStatusCode.ServiceUnavailable && response.Headers.RetryAfter is null)
            throw new Exception($"{name}: missing retry guidance.");
    }
    Console.WriteLine($"PASS {++passed}: {name}");
}

try
{
    await Check("public requests do not require a database account lookup", "/public", HttpStatusCode.OK);
    await Check("protected requests require authentication", "/admin", HttpStatusCode.Unauthorized);
    await Check("active confirmed administrator is authorized", "/admin", HttpStatusCode.OK, Token("active"));
    await Check("patient role cannot access administration", "/admin", HttpStatusCode.Forbidden, Token("active", "Patient"));
    await Check("disabled accounts are rejected", "/admin", HttpStatusCode.Unauthorized, Token("disabled"));
    await Check("unconfirmed accounts are rejected", "/admin", HttpStatusCode.Unauthorized, Token("unconfirmed"));
    await Check("missing accounts are rejected", "/admin", HttpStatusCode.Unauthorized, Token("missing"));
    await Check("revoked token versions are rejected", "/admin", HttpStatusCode.Unauthorized, Token("revoked"));
    await Check("expired tokens are rejected", "/admin", HttpStatusCode.Unauthorized, Token("active", expired: true));
    await Check("invalid signatures are rejected", "/admin", HttpStatusCode.Unauthorized, Token("active", wrongKey: true));
    var lookups = store.LookupCount;
    await Check("missing account claims fail before a database query", "/admin", HttpStatusCode.Unauthorized, Token(null));
    await Check("malformed versions fail before a database query", "/admin", HttpStatusCode.Unauthorized, Token("active", version: "broken"));
    if (store.LookupCount != lookups) throw new Exception("Malformed credentials reached the account store.");
    await Check("legacy version-zero tokens remain supported", "/admin", HttpStatusCode.OK, Token("active", version: null));
    var allowedCalls = privateCalls;
    await Check("account database failure returns safe 503 rather than 401", "/admin", HttpStatusCode.ServiceUnavailable, Token("db-error"), true);
    await Check("account timeout returns safe 503", "/admin", HttpStatusCode.ServiceUnavailable, Token("timeout"), true);
    if (privateCalls != allowedCalls) throw new Exception("Database failure bypassed account authorization.");
    await Check("unhandled SQL errors have a safe service response", "/database-error", HttpStatusCode.ServiceUnavailable, safeProblem: true);
    await Check("unexpected failures do not expose stack traces", "/unexpected-error", HttpStatusCode.InternalServerError, safeProblem: true);
    await Check("bad request status is preserved", "/bad-request", HttpStatusCode.BadRequest, safeProblem: true);

    foreach (var kind in new[] { "cancel-sql", "cancel-task" })
    {
        using var cancellation = new CancellationTokenSource();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/admin");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(kind));
        request.Headers.Add("X-Regression-Case", kind);
        var errorCount = logs.ErrorCount;
        var sending = client.SendAsync(request, cancellation.Token);
        await store.Started(kind).Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();
        try { using var response = await sending; throw new Exception("Cancelled HTTP request unexpectedly completed."); }
        catch (OperationCanceledException) { }
        var status = await completed.GetOrAdd(kind, _ => new(TaskCreationOptions.RunContinuationsAsynchronously))
            .Task.WaitAsync(TimeSpan.FromSeconds(5));
        if (status != 499 || logs.ErrorCount != errorCount || privateCalls != allowedCalls)
            throw new Exception($"{kind}: cancellation was treated as a server error or permitted private access.");
        Console.WriteLine($"PASS {++passed}: {kind} exits safely without a SQL error response");
    }
    using (var cancellation = new CancellationTokenSource())
    using (var request = new HttpRequestMessage(HttpMethod.Get, "/cancelled-appointments"))
    {
        request.Headers.Add("X-Regression-Case", "cancel-controller-query");
        var errorCount = logs.ErrorCount;
        var sending = client.SendAsync(request, cancellation.Token);
        await queryStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();
        try { using var response = await sending; throw new Exception("Cancelled query unexpectedly completed."); }
        catch (OperationCanceledException) { }
        var status = await completed.GetOrAdd("cancel-controller-query", _ => new(TaskCreationOptions.RunContinuationsAsynchronously))
            .Task.WaitAsync(TimeSpan.FromSeconds(5));
        if (status != 499 || logs.ErrorCount != errorCount)
            throw new Exception("Cancelled controller SQL query was logged as a service failure.");
        Console.WriteLine($"PASS {++passed}: navigation cancels a controller SQL query without a server error response");
    }
    await Check("service still responds after cancelled controller queries", "/public", HttpStatusCode.OK);
    Console.WriteLine($"All {passed} backend HTTP regression checks passed. No real database or account was modified.");
}
finally { await app.StopAsync(); }

sealed class SyntheticSqlException(string message) : DbException(message) { }

sealed class SyntheticAccounts : IAccountTokenStore
{
    private int lookups;
    private readonly ConcurrentDictionary<string, TaskCompletionSource> started = new();
    public int LookupCount => Volatile.Read(ref lookups);
    public TaskCompletionSource Started(string id) => started.GetOrAdd(id, _ => new(TaskCreationOptions.RunContinuationsAsynchronously));
    public async Task<AccountTokenState?> FindAsync(string userId, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref lookups);
        if (userId == "db-error") throw new SyntheticSqlException("PRIVATE SQL connection details");
        if (userId == "timeout") throw new TimeoutException("PRIVATE database timeout");
        if (userId.StartsWith("cancel-", StringComparison.Ordinal))
        {
            Started(userId).TrySetResult();
            try { await Task.Delay(Timeout.Infinite, cancellationToken); }
            catch (OperationCanceledException) when (userId == "cancel-sql")
            { throw new SyntheticSqlException("A severe error occurred. Operation cancelled by user."); }
        }
        return userId switch
        {
            "missing" => null,
            "disabled" => new(false, true, 0),
            "unconfirmed" => new(true, false, 0),
            "revoked" => new(true, true, 1),
            _ => new(true, true, 0)
        };
    }
}

sealed class CapturedLogs : ILoggerProvider
{
    private int errors;
    public int ErrorCount => Volatile.Read(ref errors);
    public ILogger CreateLogger(string categoryName) => new CapturedLogger(this);
    public void Dispose() { }
    private sealed class CapturedLogger(CapturedLogs owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        { if (logLevel >= LogLevel.Error) Interlocked.Increment(ref owner.errors); }
    }
}
