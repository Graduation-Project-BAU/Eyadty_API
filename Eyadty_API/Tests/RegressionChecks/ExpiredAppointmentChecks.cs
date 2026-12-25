using System.Reflection;
using System.Security.Claims;
using Eyadty_API.Controllers;
using Eyadty_API.Data;
using Eyadty_API.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

internal static class ExpiredAppointmentChecks
{
    public static async Task RunAsync()
    {
        var now = DateTimeOffset.Parse("2030-12-25T09:00:00Z");
        await using var db = new TestDb(new DbContextOptionsBuilder<TestDb>().UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync(); await db.Database.EnsureCreatedAsync();
        var patient = new Patient { User = new ApplicationUser { FullName = "QA patient" } };
        var department = new Department { Name = "QA", Description = "QA" };
        var doctor = new Doctor { User = new ApplicationUser { FullName = "QA doctor" }, Department = department, Specialty = "QA", AppointmentDurationMinutes = 30 };
        Appointment Make(DateTimeOffset end, bool cancelled = false) => new() { Patient = patient, Doctor = doctor, Department = department, StartsAt = end.AddMinutes(-30), EndsAt = end, CancelledAt = cancelled ? end.AddHours(-1) : null };
        var expired = Make(now.AddDays(-1)); var future = Make(now.AddDays(1)); var cancelled = Make(now.AddDays(-1), true); var boundary = Make(now);
        var completed = new Visit { Appointment = Make(now.AddDays(2)), StartedAt = now, CompletedAt = now };
        db.AddRange(expired, future, cancelled, boundary, completed); await db.SaveChangesAsync();
        db.DoctorRatings.Add(new DoctorRating { VisitId = completed.Id, Stars = 4, UpdatedAt = now.AddHours(-1) }); await db.SaveChangesAsync();
        var migration = new Eyadty_API.Migrations.AddAppointmentRatings();
        var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        migration.GetType().GetMethod("Up", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(migration, [builder]);
        await db.Database.ExecuteSqlRawAsync(builder.Operations.OfType<SqlOperation>().Single().Sql);
        if ((await db.AppointmentRatings.SingleAsync()).Stars != 4 || await db.Visits.CountAsync() != 1) throw new Exception("Legacy rating migration lost data or created visits");
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, patient.User.Id)], "QA"));
        var ratings = new RatingsController(db, new FixedClock(now)) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = principal } } };
        var appointments = new AppointmentsController(db, new FixedClock(now)) { ControllerContext = ratings.ControllerContext };
        var blocking = await AppointmentQueries.BlockingRebooking(db, patient.Id, doctor.Id, now).Select(a => a.Id).ToListAsync();
        if (!blocking.SequenceEqual([future.Id])) throw new Exception("Expired bookings still block a new appointment");
        var response = await appointments.GetAppointments("past", default);
        var past = (IEnumerable<Eyadty_API.DTOs.Appointments.AppointmentResponseDto>)((OkObjectResult)response.Result!).Value!;
        if (past.Single(a => a.Id == expired.Id).Status != "Ended") throw new Exception("Past booking still appears active");
        if (await ratings.SaveAppointment(future.Id, new RatingRequest { Stars = 3 }, default) is not ConflictObjectResult ||
            await ratings.SaveAppointment(cancelled.Id, new RatingRequest { Stars = 3 }, default) is not ConflictObjectResult) throw new Exception("Future or cancelled booking accepted a rating");
        ratings.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "another-user")], "QA"));
        if (await ratings.SaveAppointment(expired.Id, new RatingRequest { Stars = 3 }, default) is not NotFoundResult) throw new Exception("Another patient could rate the booking");
        ratings.HttpContext.User = principal;
        var pending = System.Text.Json.JsonSerializer.Serialize(((OkObjectResult)await ratings.Pending(default)).Value);
        if (!pending.Contains($"\"Id\":{expired.Id},") || !pending.Contains($"\"Id\":{boundary.Id},")) throw new Exception("Ended bookings have no invitation");
        await ratings.SaveAppointment(expired.Id, new RatingRequest { Stars = 5 }, default);
        await ratings.SaveAppointment(expired.Id, new RatingRequest { Stars = 1 }, default);
        await ratings.Save(completed.Id, new RatingRequest { Stars = 3 }, default);
        if (await db.AppointmentRatings.CountAsync() != 2 || await db.Visits.CountAsync() != 1) throw new Exception("Duplicate ratings or fabricated clinical visits");
        var summary = ((List<DoctorRatingSummary>)((OkObjectResult)await ratings.Summaries(default)).Value!).Single();
        if (summary.Count != 2 || summary.Average != 2) throw new Exception("Archived visit ratings were counted twice");
        var after = System.Text.Json.JsonSerializer.Serialize(((OkObjectResult)await ratings.Pending(default)).Value);
        if (after.Contains($"\"Id\":{expired.Id},")) throw new Exception("Invitation persists after rating");
        Console.WriteLine("PASS: expired and boundary-time bookings release rebooking, display Ended, offer owner-only ratings without visits, reject future/cancelled requests, preserve legacy stars and remove completed invitations.");
    }

    private sealed class FixedClock(DateTimeOffset value) : TimeProvider { public override DateTimeOffset GetUtcNow() => value; }
    private sealed class TestDb(DbContextOptions<TestDb> options) : ApplicationDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            // SQLite test adapter: preserve UTC ordering for the SQL Server/PostgreSQL DateTimeOffset model.
            foreach (var property in builder.Model.GetEntityTypes().SelectMany(type => type.GetProperties()))
                if (property.ClrType == typeof(DateTimeOffset) || property.ClrType == typeof(DateTimeOffset?))
                    property.SetValueConverter(new ValueConverter<DateTimeOffset, long>(value => value.UtcTicks, ticks => new DateTimeOffset(ticks, TimeSpan.Zero)));
        }
    }
}
