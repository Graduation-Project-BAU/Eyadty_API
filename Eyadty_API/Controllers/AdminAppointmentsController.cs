using System.ComponentModel.DataAnnotations;
using Eyadty_API.Data;
using Eyadty_API.DTOs.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Eyadty_API.Controllers;

[ApiController]
[Route("api/admin/appointments")]
[Authorize(Roles = "Admin")]
public class AdminAppointmentsController(ApplicationDbContext context) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAppointments(
      [FromQuery] DateOnly? date,
      [FromQuery, Range(1, int.MaxValue)] int? doctorId,
      [FromQuery] string? filter,
      [FromQuery, Range(1, 1000000)] int page = 1,
      [FromQuery, Range(1, 100)] int pageSize = 20,
      CancellationToken cancellationToken = default)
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

        var query = AppointmentResponses();

        if (doctorId.HasValue)
        {
            query = query.Where(a => a.DoctorId == doctorId.Value);
        }

        if (date.HasValue)
        {
            if (date.Value == DateOnly.MaxValue ||
                date.Value == DateOnly.MinValue)
            {
                return BadRequest("Date is out of range.");
            }

            var timeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Amman");

            var dayStart = new DateTimeOffset(
                TimeZoneInfo.ConvertTimeToUtc(
                    date.Value.ToDateTime(TimeOnly.MinValue),
                    timeZone));

            var dayEnd = new DateTimeOffset(
                TimeZoneInfo.ConvertTimeToUtc(
                    date.Value.AddDays(1).ToDateTime(TimeOnly.MinValue),
                    timeZone));

            query = query.Where(a =>
                a.StartsAt < dayEnd &&
                a.EndsAt > dayStart);
        }

        var now = DateTimeOffset.UtcNow;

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

        var totalCount = await query.CountAsync(cancellationToken);

        var appointments = await query
            .OrderBy(a => a.StartsAt)
            .ThenBy(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return Ok(new
        {
            page,
            pageSize,
            totalCount,
            items = appointments
        });
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<AdminAppointmentResponseDto>> GetAppointment(
        int id, CancellationToken cancellationToken)
    {
        var appointment = await AppointmentResponses()
            .SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (appointment is null)
        {
            return NotFound("Appointment not found.");
        }

        return Ok(appointment);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> CancelAppointment(
        int id, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await AppointmentLock.AcquireAsync(context, id, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var updated = await context.Appointments
            .Where(a => a.Id == id && a.CancelledAt == null && a.StartsAt > now &&
                !context.Visits.Any(v => v.AppointmentId == a.Id))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(a => a.CancelledAt, (DateTimeOffset?)now),
                cancellationToken);
        if (updated > 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return NoContent();
        }

        var appointment = await context.Appointments.AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => new { a.CancelledAt })
            .SingleOrDefaultAsync(cancellationToken);
        if (appointment is null)
        {
            return NotFound("Appointment not found.");
        }

        if (appointment.CancelledAt.HasValue)
        {
            return NoContent();
        }

        return Conflict("Only future appointments without a started visit can be cancelled.");
    }

    private IQueryable<AdminAppointmentResponseDto> AppointmentResponses() =>
        context.Appointments.AsNoTracking().Select(a => new AdminAppointmentResponseDto
        {
            Id = a.Id,
            PatientId = a.PatientId,
            PatientName = a.Patient.User.FullName,
            DoctorId = a.DoctorId,
            DoctorName = a.Doctor.User.FullName,
            DepartmentName = a.Department.Name,
            StartsAt = a.StartsAt,
            EndsAt = a.EndsAt,
            CancelledAt = a.CancelledAt,
            Status = a.CancelledAt.HasValue
    ? "Cancelled"
    : context.Visits.Any(v =>
        v.AppointmentId == a.Id && v.CompletedAt != null)
        ? "Completed"
        : context.Visits.Any(v => v.AppointmentId == a.Id)
            ? "InProgress"
            : a.EndsAt <= DateTimeOffset.UtcNow ? "Ended" : "Booked"
        });
}
