using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Eyadty_API.Controllers;
using Eyadty_API.Data;
using Eyadty_API.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

internal static class RatingChecks
{
    public static async Task RunAsync()
    {
        var name = "Eyadty_RatingsQA_" + Guid.NewGuid().ToString("N");
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer($"Server=lpc:.;Database={name};Trusted_Connection=True;TrustServerCertificate=True").Options);
        try
        {
            await db.Database.EnsureCreatedAsync();
            var patient = new Patient { User = new ApplicationUser { FullName = "QA patient" } };
            var department = new Department { Name = "QA", Description = "QA" };
            var doctor = new Doctor { User = new ApplicationUser { FullName = "QA doctor" }, Department = department, Specialty = "QA", AppointmentDurationMinutes = 30 };
            var now = DateTimeOffset.UtcNow;
            Visit Visit(bool complete) => new() { StartedAt = now, CompletedAt = complete ? now : null,
                Appointment = new Appointment { Patient = patient, Doctor = doctor, Department = department, StartsAt = now, EndsAt = now.AddMinutes(30) } };
            var completed = Visit(true); var pending = Visit(false);
            db.AddRange(completed, pending); await db.SaveChangesAsync();
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Ratings:EnableDemoRatings"] = "true" }).Build();
            var controller = new RatingsController(db, TimeProvider.System, configuration) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
            var initial = (List<DoctorRatingSummary>)((OkObjectResult)await controller.Summaries(default)).Value!;
            var demo = initial.Single();
            var again = (List<DoctorRatingSummary>)((OkObjectResult)await controller.Summaries(default)).Value!;
            if (!demo.IsDemo || demo.Count != 0 || demo.Average < 1 || demo.Average > 5 || demo != again.Single() || await db.AppointmentRatings.AnyAsync())
                throw new Exception("Demo ratings must be stable, labeled and never stored as patient reviews.");
            configuration["Ratings:EnableDemoRatings"] = "false";
            if (((List<DoctorRatingSummary>)((OkObjectResult)await controller.Summaries(default)).Value!).Count != 0)
                throw new Exception("Demo ratings cannot be disabled.");
            configuration["Ratings:EnableDemoRatings"] = "true";
            void Identity(string id) => controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], "QA"));
            Identity("not-the-owner");
            if (await controller.Save(completed.Id, new RatingRequest { Stars = 5 }, default) is not NotFoundResult) throw new Exception("Ownership check failed");
            Identity(patient.User.Id);
            if (await controller.Save(pending.Id, new RatingRequest { Stars = 5 }, default) is not ConflictObjectResult) throw new Exception("Incomplete visit accepted");
            if (await controller.Save(completed.Id, new RatingRequest { Stars = 5 }, default) is not OkObjectResult) throw new Exception("Valid rating failed");
            await controller.Save(completed.Id, new RatingRequest { Stars = 3 }, default);
            if (await db.AppointmentRatings.CountAsync() != 1 || (await db.AppointmentRatings.SingleAsync()).Stars != 3) throw new Exception("Edit created a duplicate rating");
            var summary = (OkObjectResult)await controller.Summaries(default);
            var real = ((List<DoctorRatingSummary>)summary.Value!).Single();
            if (real.IsDemo || real.Average != 3 || real.Count != 1) throw new Exception("Real ratings must completely replace the demo baseline.");
            var json = System.Text.Json.JsonSerializer.Serialize(summary.Value);
            if (!json.Contains("\"Average\":3") || !json.Contains("\"Count\":1") || json.Contains(patient.User.Id)) throw new Exception("Summary is incorrect or leaks identity");
            foreach (var stars in new[] { 0, 6 })
            {
                var invalid = new RatingRequest { Stars = stars };
                if (Validator.TryValidateObject(invalid, new ValidationContext(invalid), [], true)) throw new Exception("Invalid stars accepted");
            }
            Console.WriteLine("PASS: owner-only completed-visit ratings, edits without duplicates, private aggregate summaries, and star bounds.");
            Console.WriteLine("PASS: labeled stable demo ratings, disable switch, no synthetic database writes, and replacement by real ratings.");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
