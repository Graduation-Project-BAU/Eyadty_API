using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Eyadty_API.Data;
using Eyadty_API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Eyadty_API.Controllers;

[ApiController]
[Route("api/ratings")]
public sealed class RatingsController(ApplicationDbContext db, TimeProvider clock, IConfiguration? configuration = null) : ControllerBase
{
    [HttpGet("doctors")]
    [AllowAnonymous]
    public async Task<IActionResult> Summaries(CancellationToken ct)
    {
        var summaries = await db.AppointmentRatings.AsNoTracking()
            .GroupBy(r => r.Appointment.DoctorId)
            .Select(g => new DoctorRatingSummary(g.Key, g.Average(r => (double)r.Stars), g.Count(), false))
            .ToListAsync(ct);
        if (configuration?.GetValue<bool>("Ratings:EnableDemoRatings") == true)
        {
            var rated = summaries.Select(r => r.DoctorId).ToHashSet();
            var doctorIds = await db.Doctors.AsNoTracking().Select(d => d.Id).ToListAsync(ct);
            foreach (var id in doctorIds.Where(id => !rated.Contains(id)))
                // Stable presentation-only examples: never inserted as patient ratings.
                summaries.Add(new DoctorRatingSummary(id, (35 + id * 37L % 15) / 10d, 0, true));
        }
        return Ok(summaries);
    }

    [HttpGet("admin"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> AdminStatistics(CancellationToken ct)
    {
        // Aggregate in one database query. No patient identities or demo scores
        // are included; doctors without reviews receive five zero buckets.
        var buckets = await db.AppointmentRatings.AsNoTracking()
            .GroupBy(r => new { r.Appointment.DoctorId, r.Stars })
            .Select(g => new { g.Key.DoctorId, g.Key.Stars, Count = g.Count() })
            .ToListAsync(ct);
        var doctors = await db.Doctors.AsNoTracking()
            .Select(d => new { DoctorId = d.Id, DoctorName = d.User.FullName,
                d.DepartmentId, DepartmentName = d.Department.Name, d.User.IsActive })
            .OrderBy(d => d.DoctorName).ThenBy(d => d.DoctorId).ToListAsync(ct);
        var byDoctor = buckets.ToLookup(b => b.DoctorId);
        return Ok(doctors.Select(d =>
        {
            var stars = byDoctor[d.DoctorId].ToDictionary(b => b.Stars, b => b.Count);
            var distribution = Enumerable.Range(1, 5)
                .Select(star => new { Stars = star, Count = stars.GetValueOrDefault(star) }).ToArray();
            var count = distribution.Sum(b => b.Count);
            return new { d.DoctorId, d.DoctorName, d.DepartmentId, d.DepartmentName,
                d.IsActive, Count = count,
                Average = count == 0 ? (double?)null : distribution.Sum(b => (double)b.Stars * b.Count) / count,
                Distribution = distribution };
        }));
    }
    [HttpGet("me")]
    [Authorize(Roles = "Patient")]
    public async Task<IActionResult> Mine(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Ok(await db.AppointmentRatings.AsNoTracking().Where(r => r.Appointment.Patient.UserId == userId)
            .Select(r => new { r.AppointmentId, VisitId = db.Visits.Where(v => v.AppointmentId == r.AppointmentId).Select(v => (int?)v.Id).FirstOrDefault(), r.Stars, r.UpdatedAt }).ToListAsync(ct));
    }

    [HttpPut("visits/{visitId:int}")]
    [Authorize(Roles = "Patient")]
    public async Task<IActionResult> Save(int visitId, RatingRequest request, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var appointmentId = await db.Visits.Where(v => v.Id == visitId && v.Appointment.Patient.UserId == userId)
            .Select(v => (int?)v.AppointmentId).SingleOrDefaultAsync(ct);
        return appointmentId is null ? NotFound() : await SaveAppointment(appointmentId.Value, request, ct);
    }

    [HttpGet("pending"), Authorize(Roles = "Patient")]
    public async Task<IActionResult> Pending(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var now = clock.GetUtcNow();
        return Ok(await db.Appointments.AsNoTracking().Where(a => a.Patient.UserId == userId && a.CancelledAt == null
            && (a.EndsAt <= now || db.Visits.Any(v => v.AppointmentId == a.Id && v.CompletedAt != null))
            && !db.AppointmentRatings.Any(r => r.AppointmentId == a.Id))
            .OrderByDescending(a => a.EndsAt).Select(a => new { a.Id, a.DoctorId, DoctorName = a.Doctor.User.FullName, a.StartsAt, a.EndsAt })
            .Take(20).ToListAsync(ct));
    }

    [HttpPut("appointments/{appointmentId:int}"), Authorize(Roles = "Patient")]
    public async Task<IActionResult> SaveAppointment(int appointmentId, RatingRequest request, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var now = clock.GetUtcNow();
        var appointment = await db.Appointments.AsNoTracking().Where(a => a.Id == appointmentId && a.Patient.UserId == userId)
            .Select(a => new { a.CancelledAt, a.EndsAt, Completed = db.Visits.Any(v => v.AppointmentId == a.Id && v.CompletedAt != null) }).SingleOrDefaultAsync(ct);
        if (appointment is null) return NotFound();
        if (appointment.CancelledAt != null || (appointment.EndsAt > now && !appointment.Completed))
            return Conflict("Only ended non-cancelled appointments or completed visits can be rated.");
        var rating = await db.AppointmentRatings.FindAsync([appointmentId], ct);
        if (rating is null) { rating = new AppointmentRating { AppointmentId = appointmentId }; db.AppointmentRatings.Add(rating); }
        rating.Stars = request.Stars;
        rating.UpdatedAt = now;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (DatabaseErrors.IsUniqueViolation(ex))
        { return Conflict("This appointment was rated in another request. Refresh and try again."); }
        return Ok(new { rating.AppointmentId, rating.Stars, rating.UpdatedAt });
    }
}

public sealed class RatingRequest
{
    [Range(1, 5)] public int Stars { get; set; }
}

public sealed record DoctorRatingSummary(int DoctorId, double Average, int Count, bool IsDemo);
