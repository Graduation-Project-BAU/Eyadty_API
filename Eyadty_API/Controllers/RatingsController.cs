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
        var summaries = await db.DoctorRatings.AsNoTracking()
            .GroupBy(r => r.Visit.Appointment.DoctorId)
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

    [HttpGet("me")]
    [Authorize(Roles = "Patient")]
    public async Task<IActionResult> Mine(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Ok(await db.DoctorRatings.AsNoTracking().Where(r => r.Visit.Appointment.Patient.UserId == userId)
            .Select(r => new { r.VisitId, r.Stars, r.UpdatedAt }).ToListAsync(ct));
    }

    [HttpPut("visits/{visitId:int}")]
    [Authorize(Roles = "Patient")]
    public async Task<IActionResult> Save(int visitId, RatingRequest request, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var visit = await db.Visits.AsNoTracking().Where(v => v.Id == visitId && v.Appointment.Patient.UserId == userId)
            .Select(v => new { v.CompletedAt }).SingleOrDefaultAsync(ct);
        if (visit is null) return NotFound();
        if (visit.CompletedAt is null) return Conflict("Only completed visits can be rated.");
        var rating = await db.DoctorRatings.FindAsync([visitId], ct);
        if (rating is null) { rating = new DoctorRating { VisitId = visitId }; db.DoctorRatings.Add(rating); }
        rating.Stars = request.Stars;
        rating.UpdatedAt = clock.GetUtcNow();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (DatabaseErrors.IsUniqueViolation(ex))
        { return Conflict("This visit was rated in another request. Refresh and try again."); }
        return Ok(new { rating.VisitId, rating.Stars, rating.UpdatedAt });
    }
}

public sealed class RatingRequest
{
    [Range(1, 5)] public int Stars { get; set; }
}

public sealed record DoctorRatingSummary(int DoctorId, double Average, int Count, bool IsDemo);
