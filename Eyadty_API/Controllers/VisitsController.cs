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

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await AppointmentLock.AcquireAsync(_context, request.AppointmentId, cancellationToken);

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

        await transaction.CommitAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, new
        {
            visit.Id,
            visit.AppointmentId,
            visit.StartedAt,
            visit.CompletedAt
        });
    }
    [HttpPut("{id:int}/complete")]
    public async Task<IActionResult> CompleteVisit(
    int id,
    [FromBody] CompleteVisitDto request,
    CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return Unauthorized();
        }

        var visit = await _context.Visits
            .AsNoTracking()
            .Where(v =>
                v.Id == id &&
                v.Appointment.Doctor.UserId == userId)
            .Select(v => new
            {
                v.CompletedAt,
                v.Appointment.CancelledAt
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (visit is null)
        {
            return NotFound("Visit not found.");
        }

        if (visit.CompletedAt.HasValue)
        {
            return Conflict("Visit is already completed.");
        }

        if (visit.CancelledAt.HasValue)
        {
            return Conflict("Cannot complete a cancelled appointment's visit.");
        }

        var complaint = request.Complaint.Trim();
        var diagnosis = request.Diagnosis.Trim();
        var instructions = request.PatientInstructions?.Trim() ?? string.Empty;
        var privateNotes = request.PrivateNotes?.Trim() ?? string.Empty;
        var completedAt = DateTimeOffset.UtcNow;

        var updatedCount = await _context.Visits
            .Where(v =>
                v.Id == id &&
                v.Appointment.Doctor.UserId == userId &&
                v.CompletedAt == null &&
                v.Appointment.CancelledAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(v => v.Complaint, complaint)
                .SetProperty(v => v.Diagnosis, diagnosis)
                .SetProperty(v => v.PatientInstructions, instructions)
                .SetProperty(v => v.PrivateNotes, privateNotes)
                .SetProperty(v => v.CompletedAt, (DateTimeOffset?)completedAt),
                cancellationToken);

        if (updatedCount == 0)
        {
            return Conflict("Visit or appointment status changed. Reload and try again.");
        }

        return NoContent();
    }
    [HttpPut("{id:int}")]
    [Authorize(Roles = "Doctor")]
    public async Task<IActionResult> UpdateVisit(
    int id,
    [FromBody] UpdateVisitDto request,
    CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return Unauthorized();
        }

        var visit = await _context.Visits
            .AsNoTracking()
            .Where(v =>
                v.Id == id &&
                v.Appointment.Doctor.UserId == userId)
            .Select(v => new
            {
                v.CompletedAt,
                v.Appointment.CancelledAt
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (visit is null)
        {
            return NotFound("Visit not found.");
        }

        if (!visit.CompletedAt.HasValue)
        {
            return Conflict(
                "Only completed visits can be corrected.");
        }

        if (visit.CancelledAt.HasValue)
        {
            return Conflict(
                "Cannot update a visit for a cancelled appointment.");
        }

        var complaint = request.Complaint.Trim();
        var diagnosis = request.Diagnosis.Trim();
        var instructions = request.PatientInstructions?.Trim() ?? string.Empty;
        var privateNotes = request.PrivateNotes?.Trim() ?? string.Empty;
        var updatedAt = DateTimeOffset.UtcNow;

        var updatedCount = await _context.Visits
            .Where(v =>
                v.Id == id &&
                v.Appointment.Doctor.UserId == userId &&
                v.CompletedAt != null &&
                v.Appointment.CancelledAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(v => v.Complaint, complaint)
                .SetProperty(v => v.Diagnosis, diagnosis)
                .SetProperty(v => v.PatientInstructions, instructions)
                .SetProperty(v => v.PrivateNotes, privateNotes)
                .SetProperty(v => v.UpdatedAt, (DateTimeOffset?)updatedAt),
                cancellationToken);

        if (updatedCount == 0)
        {
            return Conflict(
                "Visit or appointment status changed. Reload and try again.");
        }

        return NoContent();
    }
}
