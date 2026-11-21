using Eyadty_API.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Eyadty_API.DTOs.Visits;
using Eyadty_API.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace Eyadty_API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Doctor")]
public class VisitsController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public VisitsController(ApplicationDbContext context)
    {
        _context = context;
    }
    [HttpPost("start")]
    public async Task<IActionResult> StartVisit(
    [FromBody] StartVisitDto request,
    CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return Unauthorized();
        }

        var appointment = await _context.Appointments
            .AsNoTracking()
            .Where(a =>
                a.Id == request.AppointmentId &&
                a.Doctor.UserId == userId)
            .Select(a => new
            {
                a.Id,
                a.StartsAt,
                a.CancelledAt
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (appointment is null)
        {
            return NotFound("Appointment not found.");
        }

        if (appointment.CancelledAt.HasValue)
        {
            return Conflict("Cannot start a visit for a cancelled appointment.");
        }

        var visitExists = await _context.Visits
            .AnyAsync(v => v.AppointmentId == appointment.Id, cancellationToken);

        if (visitExists)
        {
            return Conflict("A visit already exists for this appointment.");
        }

        var visit = new Visit
        {
            AppointmentId = appointment.Id,
            StartedAt = DateTimeOffset.UtcNow
        };

        _context.Visits.Add(visit);

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is SqlException sqlException &&
                  sqlException.Number is 2601 or 2627)
        {
            return Conflict("A visit already exists for this appointment.");
        }

        return StatusCode(StatusCodes.Status201Created, new
        {
            visit.Id,
            visit.AppointmentId,
            visit.StartedAt,
            visit.CompletedAt
        });
    }
}