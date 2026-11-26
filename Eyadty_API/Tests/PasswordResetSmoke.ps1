#Requires -Version 7
param([string] $SqlServer = 'lpc:.')
$ErrorActionPreference = 'Stop'
$project = Join-Path (Split-Path $PSScriptRoot -Parent) 'Eyadty_API.csproj'
$testDirectory = Join-Path ([IO.Path]::GetTempPath()) ('Eyadty-ResetTests-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testDirectory | Out-Null
$escapedProject = [Security.SecurityElement]::Escape($project)
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
  <ItemGroup><ProjectReference Include="$escapedProject"/><FrameworkReference Include="Microsoft.AspNetCore.App"/></ItemGroup>
</Project>
"@ | Set-Content -LiteralPath (Join-Path $testDirectory 'ResetTests.csproj')
@'
using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Eyadty_API.Data;
using Eyadty_API.Models;
using Eyadty_API.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

var databaseName = "Eyadty_ResetTest_" + Guid.NewGuid().ToString("N");
var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
{
    ["PasswordReset:HashKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
    ["Gmail:SenderEmail"] = "sender@example.test", ["Gmail:ClientId"] = "fake-client",
    ["Gmail:ClientSecret"] = "fake-secret", ["Gmail:RefreshToken"] = "fake-refresh"
}).Build();
var clock = new TestClock();
var sender = new TestSender();
var services = new ServiceCollection();
services.AddLogging();
services.AddSingleton<IConfiguration>(settings);
services.AddSingleton<TimeProvider>(clock);
services.AddSingleton<IPasswordResetEmailSender>(sender);
services.AddDbContext<ApplicationDbContext>(o => o.UseSqlServer(
    $"Server={args[0]};Database={databaseName};Integrated Security=True;TrustServerCertificate=True;Encrypt=False"));
services.AddIdentityCore<ApplicationUser>().AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>().AddDefaultTokenProviders();
services.AddDataProtection();
services.AddScoped<PasswordResetService>();
await using var provider = services.BuildServiceProvider();
const string email = "patient@example.test";
const string password = "Original!123";
string id;
void Check(bool condition, string description)
{
    if (!condition) throw new Exception(description);
    Console.WriteLine("PASS: " + description);
}
async Task Request(string address = email)
{
    await using var scope = provider.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<PasswordResetService>().RequestAsync(address, default);
}
async Task<IdentityResult> Reset(string code, string newPassword = "Changed!123")
{
    await using var scope = provider.CreateAsyncScope();
    return await scope.ServiceProvider.GetRequiredService<PasswordResetService>()
        .ResetAsync(email, code, newPassword, default);
}
async Task<PasswordResetChallenge> Challenge()
{
    await using var scope = provider.CreateAsyncScope();
    return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
        .PasswordResetChallenges.AsNoTracking().SingleAsync();
}
try
{
    await using (var scope = provider.CreateAsyncScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = email, Email = email, FullName = "Reset Test" };
        Check((await users.CreateAsync(user, password)).Succeeded, "create disposable account");
        id = user.Id;
    }
    await Request("unknown@example.test");
    Check(sender.Codes.Count == 0, "unknown accounts do not send mail");
    await Request();
    var code = sender.Last;
    Check(code.Length == 6 && code.All(char.IsDigit), "six digit code delivered only to email sender");
    Check((await Challenge()).CodeHash.Length == 64 && (await Challenge()).CodeHash != code,
        "database stores HMAC, never the plaintext code");
    await Request();
    Check(sender.Codes.Count == 1, "one minute resend cooldown");
    var wrong = code == "000000" ? "111111" : "000000";
    Check(!(await Reset(wrong)).Succeeded, "wrong code rejected");
    Check((await Challenge()).FailedAttempts == 1, "failed attempts persist");
    Check(!(await Reset(code, "weak")).Succeeded, "Identity password policy enforced");
    Check((await Challenge()).CodeHash.Length == 64, "weak password does not consume valid code");
    var results = await Task.WhenAll(Reset(code), Reset(code));
    Check(results.Count(r => r.Succeeded) == 1, "concurrent resets succeed exactly once");
    Check(!(await Reset(code)).Succeeded, "consumed code cannot be replayed");
    await using (var scope = provider.CreateAsyncScope())
    {
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(id))!;
        Check(user.TokenVersion == 1, "all previous JWT versions revoked");
        Check(await users.CheckPasswordAsync(user, "Changed!123") &&
            !await users.CheckPasswordAsync(user, password), "new password works and old password fails");
    }
    clock.Advance(TimeSpan.FromMinutes(1));
    await Request();
    code = sender.Last;
    wrong = code == "000000" ? "111111" : "000000";
    for (int i = 0; i < 5; i++) Check(!(await Reset(wrong)).Succeeded, $"incorrect attempt {i+1} rejected");
    Check(!(await Reset(code)).Succeeded, "correct code blocked after five failed attempts");
    clock.Advance(TimeSpan.FromMinutes(1));
    await Request();
    code = sender.Last;
    clock.Advance(TimeSpan.FromMinutes(10));
    Check(!(await Reset(code)).Succeeded, "code expires after ten minutes");
    await Request();
    var previous = sender.Last;
    clock.Advance(TimeSpan.FromMinutes(1));
    await Task.WhenAll(Request(), Request());
    Check(sender.Codes.Count == 5, "concurrent resend sends one code");
    Check(!(await Reset(previous)).Succeeded || previous == sender.Last, "resend replaces previous code");
    clock.Advance(TimeSpan.FromMinutes(1));
    await Request();
    Check(sender.Codes.Count == 5, "five messages per account per hour limit");
    clock.Advance(TimeSpan.FromHours(1));
    sender.Fail = true;
    await Request();
    Check((await Challenge()).CodeHash.Length == 0, "delivery failure invalidates undelivered code");
    sender.Fail = false;
    clock.Advance(TimeSpan.FromMinutes(1));
    await Request();
    code = sender.Last;
    await using (var scope = provider.CreateAsyncScope())
    {
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(id))!;
        Check((await users.ChangePasswordAsync(user,"Changed!123","Another!123")).Succeeded, "normal password change");
    }
    Check(!(await Reset(code)).Succeeded, "password change invalidates outstanding reset code");
    clock.Advance(TimeSpan.FromMinutes(1));
    await using (var scope = provider.CreateAsyncScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive,false));
    }
    var count = sender.Codes.Count;
    await Request();
    Check(sender.Codes.Count == count && !(await Reset(code)).Succeeded, "inactive accounts cannot request or reset passwords");

    using var transport = new GmailTransport();
    using var http = new HttpClient(transport);
    var gmail = new GmailPasswordResetEmailSender(http, settings);
    await gmail.SendAsync("recipient@example.test","123456",default);
    Check(transport.Calls == 2 && transport.Delivered, "Gmail refresh and MIME send requests use expected HTTPS endpoints");
    try { await gmail.SendAsync("recipient@example.test\r\nBcc: other@example.test","123456",default); throw new Exception("Injection accepted"); }
    catch (InvalidOperationException) { Check(transport.Calls == 2, "header injection rejected before HTTP"); }
}
finally
{
    await using var scope = provider.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.EnsureDeletedAsync();
    Console.WriteLine("Disposable database removed.");
}

sealed class TestClock : TimeProvider
{
    private DateTimeOffset now = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => now;
    public void Advance(TimeSpan duration) => now += duration;
}
sealed class TestSender : IPasswordResetEmailSender
{
    public ConcurrentQueue<string> Codes { get; } = new();
    public string Last => Codes.Last();
    public bool Fail { get; set; }
    public Task SendAsync(string recipient, string code, CancellationToken cancellationToken)
    {
        if (Fail) throw new HttpRequestException("Simulated mail failure");
        Codes.Enqueue(code);
        return Task.CompletedTask;
    }
}
sealed class GmailTransport : HttpMessageHandler
{
    public int Calls { get; private set; }
    public bool Delivered { get; private set; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        if (request.Method != HttpMethod.Post) throw new Exception("Expected POST");
        if (request.RequestUri!.AbsoluteUri == "https://oauth2.googleapis.com/token")
        {
            var content = await request.Content!.ReadAsStringAsync(cancellationToken);
            if (!content.Contains("grant_type=refresh_token") || !content.Contains("refresh_token=fake-refresh")) throw new Exception("Invalid refresh request");
            return new(HttpStatusCode.OK) { Content = new StringContent("{\"access_token\":\"fake-access\"}") };
        }
        if (request.RequestUri.AbsoluteUri != "https://gmail.googleapis.com/gmail/v1/users/me/messages/send" ||
            request.Headers.Authorization?.ToString() != "Bearer fake-access") throw new Exception("Invalid send endpoint/auth");
        using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
        var raw = json.RootElement.GetProperty("raw").GetString()!.Replace('-','+').Replace('_','/');
        raw = raw.PadRight((raw.Length + 3) / 4 * 4, '=');
        var mime = Encoding.UTF8.GetString(Convert.FromBase64String(raw));
        var body = Encoding.UTF8.GetString(Convert.FromBase64String(mime.Split("\r\n\r\n",2)[1]));
        Delivered = mime.Contains("To: recipient@example.test\r\n") && body.Contains("123456") && body.Contains("10 minutes");
        return new(HttpStatusCode.OK) { Content = new StringContent("{\"id\":\"fake-message\"}") };
    }
}
'@ | Set-Content -LiteralPath (Join-Path $testDirectory 'Program.cs')
dotnet run --project (Join-Path $testDirectory 'ResetTests.csproj') -- $SqlServer
if ($LASTEXITCODE -ne 0) { throw 'Password reset smoke tests failed.' }
