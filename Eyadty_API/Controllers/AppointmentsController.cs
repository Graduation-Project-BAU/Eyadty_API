using Eyadty_API.Data;
using Eyadty_API.DTOs.Appointments;
using Eyadty_API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Data;
using System.Security.Claims;
using static System.Net.WebRequestMethods;

namespace Eyadty_API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Patient")]
public class AppointmentsController(ApplicationDbContext context) : ControllerBase
{
    private static readonly TimeZoneInfo ClinicTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Asia/Amman");

    [HttpPost]
    public async Task<IActionResult> CreateAppointment(
        [FromBody] CreateAppointmentDto request, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null)
        {
            return Unauthorized();
        }

        var patientId = await context.Patients
            .Where(p => p.UserId == userId)
            .Select(p => (int?)p.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (patientId is null)
        {
            return Forbid();
        }

        var startsAt = request.StartsAt!.Value.ToUniversalTime();
        // PostgreSQL takes a serializable snapshot before waiting for the advisory
        // lock. Read committed gives the overlap query a fresh snapshot after the
        // patient and doctor locks are acquired. Those locks serialize bookings.
        var isolation = context.Database.IsNpgsql()
            ? IsolationLevel.ReadCommitted : IsolationLevel.Serializable;
        await using var transaction = await context.Database.BeginTransactionAsync(
            isolation, cancellationToken);

        // Serialize booking requests for this doctor, even when no appointments exist yet.
        var patientLockResource =
      $"Eyadty:Appointments:Patient:{patientId.Value}";

        var doctorLockResource =
            $"Eyadty:Appointments:Doctor:{request.DoctorId}";

        try
        {
            await DatabaseLock.AcquireAsync(context, patientLockResource, cancellationToken, 5000);
            await DatabaseLock.AcquireAsync(context, doctorLockResource, cancellationToken, 5000);
        }
        catch (Exception ex) when (DatabaseErrors.IsBusy(ex))
        {
            return Problem(
                "Booking is temporarily busy. Try again.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        var doctor = await context.Doctors
     .Where(d => d.Id == request.DoctorId)
     .Select(d => new
     {
         d.DepartmentId,
         d.AppointmentDurationMinutes,
         DoctorBookingEnabled = d.IsBookingEnabled,
         DoctorAccountActive = d.User.IsActive,
         DepartmentBookingEnabled = d.Department.IsBookingEnabled
     })
     .SingleOrDefaultAsync(cancellationToken);

        if (doctor is null)
        {
            return NotFound("Doctor not found.");
        }

        var hasUncompletedAppointmentWithDoctor = await context.Appointments
            .AnyAsync(a =>
                a.PatientId == patientId.Value &&
                a.DoctorId == request.DoctorId &&
                a.CancelledAt == null &&
                !context.Visits.Any(v =>
                    v.AppointmentId == a.Id &&
                    v.CompletedAt != null),
                cancellationToken);

        if (hasUncompletedAppointmentWithDoctor)
        {
            return Conflict(
                "You already have an active appointment with this doctor. Complete the visit before booking another appointment.");
        }

        if (!doctor.DepartmentBookingEnabled)
        {
            return Conflict("Booking is disabled for this department.");
        }

        if (!doctor.DoctorBookingEnabled || !doctor.DoctorAccountActive)
        {
            return Conflict("Booking is disabled for this doctor.");
        }
        if (startsAt <= DateTimeOffset.UtcNow)
        {
            return BadRequest("The appointment must start in the future.");
        }

        var clinicStart = TimeZoneInfo.ConvertTime(startsAt, ClinicTimeZone);
        var startTime = clinicStart.TimeOfDay;
        var duration = TimeSpan.FromMinutes(doctor.AppointmentDurationMinutes);
        var hours = await context.DoctorWorkingHours
            .AsNoTracking()
            .Where(h => h.DoctorId == request.DoctorId && h.DayOfWeek == clinicStart.DayOfWeek)
            .ToListAsync(cancellationToken);

        var matchesSlot = hours.Any(h =>
            startTime >= h.StartTime.ToTimeSpan() &&
            h.EndTime.ToTimeSpan() - startTime >= duration &&
            (startTime - h.StartTime.ToTimeSpan()).Ticks % duration.Ticks == 0);
        if (!matchesSlot)
        {
            return BadRequest("The start time must match a slot in the doctor's working hours.");
        }

        var endsAt = startsAt + duration;
        var overlaps = await context.Appointments.AnyAsync(a =>
    a.DoctorId == request.DoctorId &&
    a.CancelledAt == null &&
    a.StartsAt < endsAt &&
    a.EndsAt > startsAt,
    cancellationToken);
        if (overlaps)
        {
            return Conflict("The requested slot is already booked.");
        }
        var patientHasOverlap = await context.Appointments
    .AnyAsync(a =>
        a.PatientId == patientId.Value &&
        a.CancelledAt == null &&
        a.StartsAt < endsAt &&
        a.EndsAt > startsAt,
        cancellationToken);

        if (patientHasOverlap)
        {
            return Conflict(
                "You already have another appointment during this time.");
        }
        var appointment = new Appointment
        {
            DoctorId = request.DoctorId,
            PatientId = patientId.Value,
            DepartmentId = doctor.DepartmentId,
            StartsAt = startsAt,
            EndsAt = endsAt
        };

        context.Appointments.Add(appointment);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return StatusCode(StatusCodes.Status201Created, new
        {
            appointment.Id,
            appointment.DoctorId,
            appointment.StartsAt,
            appointment.EndsAt
        });
    }

    [HttpGet("me")]
    public async Task<ActionResult<List<AppointmentResponseDto>>> GetAppointments(
     [FromQuery] string? filter,
     CancellationToken cancellationToken)
    {
        filter = filter?.Trim().ToLowerInvariant();

        if (!string.IsNullOrEmpty(filter) &&
            filter != "upcoming" &&
            filter != "past" &&
            filter != "cancelled")
        {
            return BadRequest(
                "Filter must be upcoming, past, or cancelled.");
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return Unauthorized();
        }

        var patientId = await context.Patients
            .Where(p => p.UserId == userId)
            .Select(p => (int?)p.Id)
            .SingleOrDefaultAsync(cancellationToken);

        if (patientId is null)
        {
            return Forbid();
        }

        var now = DateTimeOffset.UtcNow;

        var query = context.Appointments
            .AsNoTracking()
            .Where(a => a.PatientId == patientId.Value);

        if (filter == "upcoming")
        {
            query = query.Where(a =>
                a.CancelledAt == null &&
                a.StartsAt > now);
        }
        else if (filter == "past")
        {
            query = query.Where(a =>
                a.CancelledAt == null &&
                a.EndsAt <= now);
        }
        else if (filter == "cancelled")
        {
            query = query.Where(a => a.CancelledAt != null);
        }

        var appointments = await query
            .OrderBy(a => a.StartsAt)
            .Select(a => new AppointmentResponseDto
            {
                Id = a.Id,
                DoctorId = a.DoctorId,
                DoctorName = a.Doctor.User.FullName,
                Specialty = a.Doctor.Specialty,
                DepartmentId = a.DepartmentId,
                DepartmentName = a.Department.Name,
                StartsAt = a.StartsAt,
                EndsAt = a.EndsAt,
                CancelledAt = a.CancelledAt,
                Status = a.CancelledAt.HasValue
                    ? "Cancelled"
                    : context.Visits.Any(v =>
                        v.AppointmentId == a.Id &&
                        v.CompletedAt != null)
                        ? "Completed"
                        : context.Visits.Any(v =>
                            v.AppointmentId == a.Id)
                            ? "InProgress"
                            : "Booked"
            })
            .ToListAsync(cancellationToken);

        return Ok(appointments);
    }
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> CancelAppointment(
    int id,
    CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return Unauthorized();
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await AppointmentLock.AcquireAsync(context, id, cancellationToken);
        var now = DateTimeOffset.UtcNow;

        var cancelledCount = await context.Appointments
            .Where(a =>
                a.Id == id &&
                a.Patient.UserId == userId &&
                a.CancelledAt == null &&
                a.StartsAt > now &&
                !context.Visits.Any(v => v.AppointmentId == a.Id))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    a => a.CancelledAt,
                    (DateTimeOffset?)now),
                cancellationToken);

        if (cancelledCount > 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return NoContent();
        }

        var appointment = await context.Appointments
            .AsNoTracking()
            .Where(a => a.Id == id && a.Patient.UserId == userId)
            .Select(a => new
            {
                a.CancelledAt
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (appointment is null)
        {
            return NotFound();
        }

        if (appointment.CancelledAt.HasValue)
        {
            return NoContent();
        }

        return Conflict("An appointment that has started or has a visit cannot be cancelled.");
    }
   
}
