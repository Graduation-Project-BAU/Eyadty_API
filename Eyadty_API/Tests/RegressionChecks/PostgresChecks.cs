using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Eyadty_API.Controllers;
using Eyadty_API.Data;
using Eyadty_API.Infrastructure;
using Eyadty_API.Models;
using Eyadty_API.Security;
using Eyadty_API.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using System.Threading.RateLimiting;

internal static class PostgresChecks
{
    public static async Task RunAsync()
    {
        var connection = Environment.GetEnvironmentVariable("EYADTY_TEST_POSTGRES")
            ?? throw new InvalidOperationException("Set EYADTY_TEST_POSTGRES to an isolated local PostgreSQL test database.");
        var target = new NpgsqlConnectionStringBuilder(connection);
        if (target.Host is not ("127.0.0.1" or "localhost") ||
            target.Database?.StartsWith("eyadty_deployment_test", StringComparison.Ordinal) != true)
            throw new InvalidOperationException("Integration checks only allow local eyadty_deployment_test databases.");

        const string secret = "Synthetic-deployment-test-key-123456789012345678901234567890";
        const string password = "SyntheticOnly!123";
        var tag = Guid.NewGuid().ToString("N")[..10];
        var emails = new CapturedEmails();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ApiSettings:SigningKey"] = secret, ["PasswordReset:HashKey"] = secret,
            ["BootstrapAdmin:Email"] = "deployment-admin@example.test",
            ["BootstrapAdmin:Password"] = password,
        });
        builder.Services.AddDbContext<ApplicationDbContext, PostgresApplicationDbContext>(options => options.UseNpgsql(connection));
        builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
        {
            options.SignIn.RequireConfirmedEmail = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
        }).AddEntityFrameworkStores<ApplicationDbContext>().AddDefaultTokenProviders();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<IAccountTokenStore, AccountTokenStore>();
        builder.Services.AddScoped<EmailConfirmationService>();
        builder.Services.AddScoped<PasswordResetService>();
        builder.Services.AddSingleton<IEmailConfirmationSender>(emails);
        builder.Services.AddSingleton<IPasswordResetEmailSender>(emails);
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<ApiExceptionHandler>();
        builder.Services.AddRateLimiter(options => options.AddPolicy("password-recovery", _ =>
            RateLimitPartition.GetConcurrencyLimiter("checks", _ => new ConcurrencyLimiterOptions { PermitLimit = 100 })));
        builder.Services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultForbidScheme = JwtBearerDefaults.AuthenticationScheme;
        }).AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
                ValidateIssuer = true, ValidIssuer = "Eyadty_API", ValidateAudience = true, ValidAudience = "Eyadty",
                ValidateLifetime = true,
            };
            options.Events = new JwtBearerEvents { OnTokenValidated = AccountTokenValidation.ValidateAsync, OnChallenge = AccountTokenValidation.ChallengeAsync };
        });
        builder.Services.AddAuthorization();
        builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
        await using var app = builder.Build();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await database.Database.MigrateAsync();
            await database.Database.MigrateAsync();
            if (database.Database.HasPendingModelChanges()) throw new Exception("PostgreSQL migration snapshot differs from the runtime model.");
        }
        await IdentityBootstrap.InitializeAsync(app.Services, builder.Configuration);
        await IdentityBootstrap.InitializeAsync(app.Services, builder.Configuration);
        app.UseExceptionHandler();
        app.UseMiddleware<RequestCancellationMiddleware>();
        app.UseRouting();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        using var client = new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(60) };
        var passed = 0;
        async Task<JsonElement> Send(string name, HttpMethod method, string path, object? body, HttpStatusCode expected, string? token = null)
        {
            using var request = new HttpRequestMessage(method, path);
            if (body is not null) request.Content = JsonContent.Create(body);
            if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await client.SendAsync(request);
            var text = await response.Content.ReadAsStringAsync();
            if (response.StatusCode != expected) throw new Exception($"{name}: expected {(int)expected}, got {(int)response.StatusCode}: {text}");
            Console.WriteLine($"PASS {++passed}: {name}");
            return text.Length == 0 ? default : response.Content.Headers.ContentType?.MediaType?.Contains("json") == true
                ? JsonDocument.Parse(text).RootElement.Clone() : JsonSerializer.SerializeToElement(text);
        }
        async Task<string> Login(string email) => (await Send("sign in on PostgreSQL", HttpMethod.Post, "/api/auth/login", new { email, password }, HttpStatusCode.OK)).GetProperty("token").GetString()!;
        async Task<string> Register(string suffix)
        {
            var email = $"deployment-{tag}-{suffix}@example.test";
            await Send("register patient and capture confirmation email", HttpMethod.Post, "/api/auth/register",
                new { email, password, fullName = "Deployment patient", dateOfBirth = "2000-01-01" }, HttpStatusCode.Created);
            await Send("unconfirmed account cannot sign in", HttpMethod.Post, "/api/auth/login", new { email, password }, HttpStatusCode.Forbidden);
            await Send("confirm patient email", HttpMethod.Post, "/api/auth/confirm-email", new { email, code = emails.Confirmations[email] }, HttpStatusCode.NoContent);
            return await Login(email);
        }
        try
        {
            var admin = await Login("deployment-admin@example.test");
            var department = await Send("create department", HttpMethod.Post, "/api/departments", new { name = $"Deployment {tag}", description = "Isolated integration data", isBookingEnabled = true }, HttpStatusCode.Created, admin);
            var departmentId = department.GetProperty("id").GetInt32();
            await Send("PostgreSQL duplicate department becomes conflict", HttpMethod.Post, "/api/departments", new { name = $"Deployment {tag}", description = "Duplicate", isBookingEnabled = true }, HttpStatusCode.Conflict, admin);
            var doctorEmail = $"deployment-{tag}-doctor@example.test";
            var doctor = await Send("create doctor", HttpMethod.Post, "/api/doctors", new { email = doctorEmail, password, fullName = "Deployment doctor", specialty = "General", departmentId, appointmentDurationMinutes = 30 }, HttpStatusCode.Created, admin);
            var doctorId = doctor.GetProperty("id").GetInt32();
            await Send("request doctor confirmation", HttpMethod.Post, "/api/auth/request-email-confirmation", new { email = doctorEmail }, HttpStatusCode.OK);
            await Send("confirm doctor email", HttpMethod.Post, "/api/auth/confirm-email", new { email = doctorEmail, code = emails.Confirmations[doctorEmail] }, HttpStatusCode.NoContent);
            var doctorToken = await Login(doctorEmail);
            var tomorrow = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Amman")).Date.AddDays(1);
            await Send("save doctor schedule using transaction locks", HttpMethod.Put, $"/api/doctors/{doctorId}/working-hours", new { hours = new[] { new { dayOfWeek = (int)tomorrow.DayOfWeek, startTime = "09:00:00", endTime = "17:00:00" } } }, HttpStatusCode.NoContent, admin);
            await Send("administrator enables doctor booking", HttpMethod.Patch, $"/api/doctors/{doctorId}/booking-status", new { isBookingEnabled = true }, HttpStatusCode.NoContent, admin);
            var patient = await Register("patient");
            var secondPatient = await Register("second");
            await Send("patient profile query", HttpMethod.Get, "/api/patients/me", null, HttpStatusCode.OK, patient);
            await Send("doctor availability query", HttpMethod.Get, $"/api/doctors/{doctorId}/availability?date={tomorrow:yyyy-MM-dd}", null, HttpStatusCode.OK);
            var startsAt = new DateTimeOffset(tomorrow.AddHours(9), TimeSpan.FromHours(3));
            var appointment = await Send("book appointment with UTC timestamp conversion", HttpMethod.Post, "/api/appointments", new { doctorId, startsAt }, HttpStatusCode.Created, patient);
            var appointmentId = appointment.GetProperty("id").GetInt32();
            await Send("overlapping booking is rejected", HttpMethod.Post, "/api/appointments", new { doctorId, startsAt }, HttpStatusCode.Conflict, secondPatient);
            await Send("administrator appointment projection and paging", HttpMethod.Get, "/api/admin/appointments?page=1&pageSize=20", null, HttpStatusCode.OK, admin);
            await Send("administrator date and doctor filter", HttpMethod.Get, $"/api/admin/appointments?date={tomorrow:yyyy-MM-dd}&doctorId={doctorId}", null, HttpStatusCode.OK, admin);
            await Send("administrator account roles projection", HttpMethod.Get, "/api/admin/users?page=1&pageSize=20", null, HttpStatusCode.OK, admin);
            await Send("patient cannot read administrator accounts", HttpMethod.Get, "/api/admin/users", null, HttpStatusCode.Forbidden, patient);
            await Send("cancel appointment", HttpMethod.Delete, $"/api/admin/appointments/{appointmentId}", null, HttpStatusCode.NoContent, admin);
            var rebooked = await Send("cancelled slot can be booked again", HttpMethod.Post, "/api/appointments", new { doctorId, startsAt }, HttpStatusCode.Created, secondPatient);
            var visit = await Send("start visit using shared transaction lock", HttpMethod.Post, "/api/visits/start", new { appointmentId = rebooked.GetProperty("id").GetInt32() }, HttpStatusCode.Created, doctorToken);
            var visitId = visit.GetProperty("id").GetInt32();
            await Send("complete visit with UTC timestamps", HttpMethod.Put, $"/api/visits/{visitId}/complete", new { complaint = "Test complaint", diagnosis = "Test diagnosis", patientInstructions = "Test instructions", privateNotes = "Private integration note" }, HttpStatusCode.NoContent, doctorToken);
            var items = new[] { new { medicationName = "Test medication", dose = "5 mg", frequency = "Daily", duration = "7 days", quantity = 7, unit = "tablets" } };
            var prescription = await Send("create prescription with decimal quantity", HttpMethod.Post, "/api/prescriptions", new { visitId, items }, HttpStatusCode.Created, doctorToken);
            var prescriptionId = prescription.GetProperty("id").GetInt32();
            await Send("update prescription using PostgreSQL transaction lock", HttpMethod.Put, $"/api/prescriptions/{prescriptionId}", new { items }, HttpStatusCode.NoContent, doctorToken);
            await Send("patient reads their prescription", HttpMethod.Get, $"/api/prescriptions/{prescriptionId}", null, HttpStatusCode.OK, secondPatient);
            await Send("other patient cannot read prescription", HttpMethod.Get, $"/api/prescriptions/{prescriptionId}", null, HttpStatusCode.NotFound, patient);
            var records = await Send("patient completed visits projection", HttpMethod.Get, "/api/patients/me/visits", null, HttpStatusCode.OK, secondPatient);
            if (records.ToString().Contains("Private integration note")) throw new Exception("Private doctor notes leaked to the patient.");
            async Task<HttpStatusCode> RaceBooking(string token)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "/api/appointments")
                { Content = JsonContent.Create(new { doctorId, startsAt = startsAt.AddHours(1) }) };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var response = await client.SendAsync(request);
                return response.StatusCode;
            }
            var races = await Task.WhenAll(RaceBooking(patient), RaceBooking(secondPatient));
            if (races.Count(status => status == HttpStatusCode.Created) != 1 ||
                races.Any(status => status is not (HttpStatusCode.Created or HttpStatusCode.Conflict or HttpStatusCode.ServiceUnavailable)))
                throw new Exception("Concurrent bookings were not serialized safely.");
            Console.WriteLine($"PASS {++passed}: concurrent requests create only one booking");
            var otherEmail = $"deployment-{tag}-other-doctor@example.test";
            var otherDoctor = await Send("create second doctor", HttpMethod.Post, "/api/doctors", new
            {
                email = otherEmail, password, fullName = "Second deployment doctor", specialty = "General",
                departmentId, appointmentDurationMinutes = 30
            }, HttpStatusCode.Created, admin);
            var otherId = otherDoctor.GetProperty("id").GetInt32();
            await Send("request second doctor confirmation", HttpMethod.Post, "/api/auth/request-email-confirmation", new { email = otherEmail }, HttpStatusCode.OK);
            await Send("confirm second doctor", HttpMethod.Post, "/api/auth/confirm-email", new { email = otherEmail, code = emails.Confirmations[otherEmail] }, HttpStatusCode.NoContent);
            await Send("set second doctor schedule", HttpMethod.Put, $"/api/doctors/{otherId}/working-hours",
                new { hours = new[] { new { dayOfWeek = (int)tomorrow.DayOfWeek, startTime = "09:00:00", endTime = "17:00:00" } } }, HttpStatusCode.NoContent, admin);
            await Send("enable second doctor booking", HttpMethod.Patch, $"/api/doctors/{otherId}/booking-status", new { isBookingEnabled = true }, HttpStatusCode.NoContent, admin);
            var racePatient = await Register("cross-doctor");
            async Task<HttpStatusCode> BookForPatient(int id, DateTimeOffset start)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "/api/appointments")
                { Content = JsonContent.Create(new { doctorId = id, startsAt = start }) };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", racePatient);
                using var response = await client.SendAsync(request);
                return response.StatusCode;
            }
            var patientRace = await Task.WhenAll(BookForPatient(doctorId, startsAt.AddHours(2)),
                BookForPatient(otherId, startsAt.AddHours(2)));
            if (patientRace.Count(s => s == HttpStatusCode.Created) != 1 ||
                patientRace.Count(s => s == HttpStatusCode.Conflict) != 1)
                throw new Exception($"Overlapping patient bookings were not rejected: {string.Join(", ", patientRace)}");
            var winner = patientRace[0] == HttpStatusCode.Created ? doctorId : otherId;
            var other = winner == doctorId ? otherId : doctorId;
            if (await BookForPatient(winner, startsAt.AddHours(2).AddMinutes(30)) != HttpStatusCode.Conflict)
                throw new Exception("A second active appointment with the same doctor should be rejected.");
            if (await BookForPatient(other, startsAt.AddHours(2).AddMinutes(30)) != HttpStatusCode.Created)
                throw new Exception("An adjacent appointment with another doctor should be allowed.");
            Console.WriteLine($"PASS {++passed}: cross-doctor overlap and duplicate active doctor rejected; adjacent slot allowed");
            string patientId;
            await using (var scope = app.Services.CreateAsyncScope())
                patientId = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync($"deployment-{tag}-patient@example.test"))!.Id;
            await Send("disable account using transaction lock", HttpMethod.Patch, $"/api/admin/users/{patientId}/status", new { isActive = false }, HttpStatusCode.NoContent, admin);
            await Send("disabled account token is revoked immediately", HttpMethod.Get, "/api/patients/me", null, HttpStatusCode.Unauthorized, patient);
            await Send("activate account", HttpMethod.Patch, $"/api/admin/users/{patientId}/status", new { isActive = true }, HttpStatusCode.NoContent, admin);
            await Send("old token remains revoked after activation", HttpMethod.Get, "/api/patients/me", null, HttpStatusCode.Unauthorized, patient);
            await Login($"deployment-{tag}-patient@example.test");
            await Send("password reset challenge persisted", HttpMethod.Post, "/api/auth/forgot-password", new { email = $"deployment-{tag}-patient@example.test" }, HttpStatusCode.OK);
            await Send("password reset transaction", HttpMethod.Post, "/api/auth/reset-password", new { email = $"deployment-{tag}-patient@example.test", code = emails.Resets[$"deployment-{tag}-patient@example.test"], newPassword = "ChangedSynthetic!123" }, HttpStatusCode.NoContent);
            await using (var firstScope = app.Services.CreateAsyncScope())
            await using (var secondScope = app.Services.CreateAsyncScope())
            {
                var first = firstScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var second = secondScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await using var firstTransaction = await first.Database.BeginTransactionAsync();
                await using var secondTransaction = await second.Database.BeginTransactionAsync();
                var resource = $"Deployment:Lock:{tag}";
                await DatabaseLock.AcquireAsync(first, resource);
                try { await DatabaseLock.AcquireAsync(second, resource, timeoutMilliseconds: 100); throw new Exception("Contended lock was granted."); }
                catch (DatabaseBusyException) { }
                await firstTransaction.RollbackAsync();
                await DatabaseLock.AcquireAsync(second, resource, timeoutMilliseconds: 1000);
                await secondTransaction.RollbackAsync();
                Console.WriteLine($"PASS {++passed}: advisory locks time out and release on transaction rollback");
            }
            Console.WriteLine($"All {passed} PostgreSQL HTTP checks passed. Migrations/bootstrap are repeatable. Only isolated local test records were changed.");
        }
        finally { await app.StopAsync(); }
    }

    private sealed class CapturedEmails : IEmailConfirmationSender, IPasswordResetEmailSender
    {
        public ConcurrentDictionary<string, string> Confirmations { get; } = new();
        public ConcurrentDictionary<string, string> Resets { get; } = new();
        public Task SendConfirmationAsync(string recipient, string code, CancellationToken cancellationToken) { Confirmations[recipient] = code; return Task.CompletedTask; }
        public Task SendAsync(string recipient, string code, CancellationToken cancellationToken) { Resets[recipient] = code; return Task.CompletedTask; }
    }
}
