using System.Security.Claims;
using Eyadty_API.Data;
using Eyadty_API.DTOs.Patients;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Eyadty_API.Models;
using Microsoft.AspNetCore.Identity;
using Eyadty_API.DTOs.Visits;
using Eyadty_API.DTOs.Prescriptions;
namespace Eyadty_API.Controllers;

using Microsoft.Data.SqlClient;
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Patient")]
public class PatientsController(
    ApplicationDbContext context,
    UserManager<ApplicationUser> userManager) : ControllerBase
{

    [HttpGet("me/prescriptions")]
    public async Task<ActionResult<List<PrescriptionResponseDto>>> GetMyPrescriptions(
        CancellationToken cancellationToken)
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
            return NotFound("Patient profile not found.");
        }

        var prescriptions = await context.Prescriptions
            .AsNoTracking()
            .Where(p => p.Visit.Appointment.PatientId == patientId.Value)
            .OrderByDescending(p => p.IssuedAt)
            .ThenByDescending(p => p.Id)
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
            .ToListAsync(cancellationToken);

        return Ok(prescriptions);
    }

    [HttpGet("me")]
    public async Task<ActionResult<PatientProfileResponseDto>> GetMyProfile(
        CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null)
        {
            return Unauthorized();
        }

        var patient = await context.Patients
            .AsNoTracking()
            .Where(p => p.UserId == userId)
            .Select(p => new PatientProfileResponseDto
            {
                Id = p.Id,
                FullName = p.User.FullName,
                Email = p.User.Email,
                PhoneNumber = p.User.PhoneNumber,
                DateOfBirth = p.DateOfBirth
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (patient is null)
        {
            return NotFound("Patient profile not found.");
        }

        return Ok(patient);
    }
    [HttpPut("me")]
    public async Task<IActionResult> UpdateMyProfile(
    [FromBody] UpdatePatientProfileDto request,
    CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return Unauthorized();
        }

        var clinicTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Amman");
        var clinicNow = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, clinicTimeZone);
        var today = DateOnly.FromDateTime(clinicNow.DateTime);

        if (request.DateOfBirth is null ||
            request.DateOfBirth.Value == DateOnly.MinValue ||
            request.DateOfBirth.Value > today)
        {
            return BadRequest("Date of birth must be a valid date that is not in the future.");
        }

        var patient = await context.Patients
            .Include(p => p.User)
            .SingleOrDefaultAsync(p => p.UserId == userId, cancellationToken);

        if (patient is null)
        {
            return NotFound("Patient profile not found.");
        }

        await using var transaction =
            await context.Database.BeginTransactionAsync(cancellationToken);

        var phoneNumber = request.PhoneNumber?.Trim();

        if (string.IsNullOrWhiteSpace(phoneNumber))
        {
            phoneNumber = null;
        }

        patient.User.FullName = request.FullName.Trim();

        if (patient.User.PhoneNumber != phoneNumber)
        {
            patient.User.PhoneNumber = phoneNumber;
            patient.User.PhoneNumberConfirmed = false;
        }

        var result = await userManager.UpdateAsync(patient.User);

        if (!result.Succeeded)
        {
            return BadRequest(result.Errors);
        }

        patient.DateOfBirth = request.DateOfBirth.Value;

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return NoContent();
    }
    [HttpGet("me/visits")]
    public async Task<ActionResult<List<PatientVisitResponseDto>>> GetMyVisits(
    CancellationToken cancellationToken)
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
            return NotFound("Patient profile not found.");
        }

        var visits = await context.Visits
            .AsNoTracking()
            .Where(v =>
                v.Appointment.PatientId == patientId.Value &&
                v.CompletedAt != null)
            .OrderByDescending(v => v.StartedAt)
            .ThenByDescending(v => v.Id)
            .Select(v => new PatientVisitResponseDto
            {
                Id = v.Id,
                AppointmentId = v.AppointmentId,
                DoctorId = v.Appointment.DoctorId,
                DoctorName = v.Appointment.Doctor.User.FullName,
                Specialty = v.Appointment.Doctor.Specialty,
                DepartmentName = v.Appointment.Department.Name,
                StartedAt = v.StartedAt,
                CompletedAt = v.CompletedAt,
                Complaint = v.Complaint,
                Diagnosis = v.Diagnosis,
                PatientInstructions = v.PatientInstructions,
                UpdatedAt = v.UpdatedAt,
            })
            .ToListAsync(cancellationToken);

        return Ok(visits);
    }
    [HttpPost("me")]
    public async Task<IActionResult> CompleteMyProfile(
    [FromBody] CompletePatientProfileDto request,
    CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return Unauthorized();
        }

        var clinicTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Amman");
        var clinicNow = TimeZoneInfo.ConvertTime(
            DateTimeOffset.UtcNow, clinicTimeZone);
        var today = DateOnly.FromDateTime(clinicNow.DateTime);

        if (request.DateOfBirth is null ||
            request.DateOfBirth.Value == DateOnly.MinValue ||
            request.DateOfBirth.Value > today)
        {
            return BadRequest(
                "Date of birth must be a valid date that is not in the future.");
        }

        var profileExists = await context.Patients
            .AnyAsync(p => p.UserId == userId, cancellationToken);

        if (profileExists)
        {
            return Conflict("Patient profile already exists.");
        }

        var patient = new Patient
        {
            UserId = userId,
            DateOfBirth = request.DateOfBirth.Value
        };

        context.Patients.Add(patient);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is SqlException sqlException &&
                  sqlException.Number is 2601 or 2627)
        {
            return Conflict("Patient profile already exists.");
        }

        return CreatedAtAction(
            nameof(GetMyProfile),
            new { patient.Id });
    }
}
