using Eyadty_API.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Eyadty_API.DTOs.Prescriptions;
using Eyadty_API.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace Eyadty_API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class PrescriptionsController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public PrescriptionsController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet("{id:int}")]
    [Authorize(Roles = "Patient,Doctor")]
    public async Task<ActionResult<PrescriptionResponseDto>> GetPrescriptionById(
        int id, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null)
        {
            return Unauthorized();
        }

        var isPatient = User.IsInRole("Patient");
        var isDoctor = User.IsInRole("Doctor");

        var prescription = await _context.Prescriptions
            .AsNoTracking()
            .Where(p => p.Id == id &&
                ((isPatient && p.Visit.Appointment.Patient.UserId == userId) ||
                 (isDoctor && p.Visit.Appointment.Doctor.UserId == userId)))
            .Select(p => new PrescriptionResponseDto
            {
                Id = p.Id,
                VisitId = p.VisitId,
                DoctorId = p.Visit.Appointment.DoctorId,
                DoctorName = p.Visit.Appointment.Doctor.User.FullName,
                IssuedAt = p.IssuedAt,
                UpdatedAt = p.UpdatedAt,
                DepartmentId = p.Visit.Appointment.DepartmentId,
                DepartmentName = p.Visit.Appointment.Department.Name,
                Items = p.Items.OrderBy(item => item.Id)
                    .Select(item => new PrescriptionItemResponseDto
                    {
                        Id = item.Id,
                        MedicationName = item.MedicationName,
                        Dose = item.Dose,
                        Frequency = item.Frequency,
                        Duration = item.Duration,
                        Quantity = item.Quantity,
                        Unit = item.Unit,
                        Instructions = item.Instructions
                    }).ToList()
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (prescription is null)
        {
            return NotFound("Prescription not found.");
        }

        return Ok(prescription);
    }

    [HttpPost]
    [Authorize(Roles = "Doctor")]
    public async Task<ActionResult<PrescriptionResponseDto>> CreatePrescription(
     [FromBody] CreatePrescriptionDto request,
     CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return Unauthorized();
        }

        if (request.Items is null ||
            request.Items.Count == 0 ||
            request.Items.Any(item => item is null))
        {
            return BadRequest(
                "At least one valid medication item is required.");
        }

        foreach (var item in request.Items)
        {
            if (item.Quantity.HasValue !=
                !string.IsNullOrWhiteSpace(item.Unit))
            {
                return BadRequest(
                    "Quantity and unit must be provided together.");
            }

            if (item.Quantity.HasValue &&
                decimal.Round(item.Quantity.Value, 2) != item.Quantity.Value)
            {
                return BadRequest(
                    "Quantity supports up to two decimal places.");
            }
        }

        var visit = await _context.Visits
            .AsNoTracking()
            .Where(v =>
                v.Id == request.VisitId &&
                v.Appointment.Doctor.UserId == userId)
            .Select(v => new
            {
                v.Id,
                v.Appointment.CancelledAt,
                v.Appointment.DoctorId,
                DoctorName = v.Appointment.Doctor.User.FullName,
                DepartmentId = v.Appointment.DepartmentId,
                DepartmentName = v.Appointment.Department.Name
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (visit is null)
        {
            return NotFound("Visit not found.");
        }

        if (visit.CancelledAt.HasValue)
        {
            return Conflict(
                "Cannot prescribe for a cancelled appointment.");
        }

        var prescriptionExists = await _context.Prescriptions
            .AnyAsync(p => p.VisitId == visit.Id, cancellationToken);

        if (prescriptionExists)
        {
            return Conflict(
                "A prescription already exists for this visit.");
        }

        var prescription = new Prescription
        {
            VisitId = visit.Id,
            IssuedAt = DateTimeOffset.UtcNow,
            Items = request.Items.Select(item => new PrescriptionItem
            {
                MedicationName = item.MedicationName.Trim(),
                Dose = item.Dose.Trim(),
                Frequency = item.Frequency.Trim(),
                Duration = item.Duration.Trim(),
                Quantity = item.Quantity,
                Unit = item.Unit?.Trim(),
                Instructions = item.Instructions?.Trim()
            }).ToList()
        };

        _context.Prescriptions.Add(prescription);

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is SqlException sqlException &&
                  sqlException.Number is 2601 or 2627)
        {
            return Conflict(
                "A prescription already exists for this visit.");
        }

        return StatusCode(
            StatusCodes.Status201Created,
            new PrescriptionResponseDto
            {
                Id = prescription.Id,
                VisitId = prescription.VisitId,
                DoctorId = visit.DoctorId,
                DoctorName = visit.DoctorName,
                DepartmentId = visit.DepartmentId,
                DepartmentName = visit.DepartmentName,
                IssuedAt = prescription.IssuedAt,
                UpdatedAt = prescription.UpdatedAt,
                Items = prescription.Items.Select(item =>
                    new PrescriptionItemResponseDto
                    {
                        Id = item.Id,
                        MedicationName = item.MedicationName,
                        Dose = item.Dose,
                        Frequency = item.Frequency,
                        Duration = item.Duration,
                        Quantity = item.Quantity,
                        Unit = item.Unit,
                        Instructions = item.Instructions
                    }).ToList()
            });
    }
    [HttpPut("{id:int}")]
    [Authorize(Roles = "Doctor")]
    public async Task<IActionResult> UpdatePrescription(
    int id,
    [FromBody] UpdatePrescriptionDto request,
    CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return Unauthorized();
        }

        if (request.Items is null ||
            request.Items.Count == 0 ||
            request.Items.Any(item => item is null))
        {
            return BadRequest(
                "At least one valid medication item is required.");
        }

        foreach (var item in request.Items)
        {
            if (item.Quantity.HasValue !=
                !string.IsNullOrWhiteSpace(item.Unit))
            {
                return BadRequest(
                    "Quantity and unit must be provided together.");
            }

            if (item.Quantity.HasValue &&
                decimal.Round(item.Quantity.Value, 2) != item.Quantity.Value)
            {
                return BadRequest(
                    "Quantity supports up to two decimal places.");
            }
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync(cancellationToken);

        var lockResource = $"Eyadty:Prescription:{id}";

        try
        {
            await _context.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int;

            EXEC @result = sys.sp_getapplock
                @Resource = {lockResource},
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = 5000;

            IF @result < 0
                THROW 51000, 'Could not acquire the prescription lock.', 1;
            """, cancellationToken);
        }
        catch (SqlException ex) when (ex.Number == 51000)
        {
            return Problem(
                "The prescription is temporarily busy. Try again.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var prescription = await _context.Prescriptions
            .Include(p => p.Visit)
            .ThenInclude(v => v.Appointment)
            .SingleOrDefaultAsync(p =>
                p.Id == id &&
                p.Visit.Appointment.Doctor.UserId == userId,
                cancellationToken);

        if (prescription is null)
        {
            return NotFound("Prescription not found.");
        }

        if (prescription.Visit.Appointment.CancelledAt.HasValue)
        {
            return Conflict(
                "Cannot update a prescription for a cancelled appointment.");
        }

        await _context.PrescriptionItems
            .Where(item => item.PrescriptionId == id)
            .ExecuteDeleteAsync(cancellationToken);

        var items = request.Items.Select(item => new PrescriptionItem
        {
            PrescriptionId = prescription.Id,
            MedicationName = item.MedicationName.Trim(),
            Dose = item.Dose.Trim(),
            Frequency = item.Frequency.Trim(),
            Duration = item.Duration.Trim(),
            Quantity = item.Quantity,
            Unit = item.Unit?.Trim(),
            Instructions = item.Instructions?.Trim()
        }).ToList();

        _context.PrescriptionItems.AddRange(items);
        prescription.UpdatedAt = DateTimeOffset.UtcNow;

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return NoContent();
    }
}
