using System.Security.Claims;
using Eyadty_API.Data;
using Eyadty_API.DTOs.Patients;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Eyadty_API.Models;
using Microsoft.AspNetCore.Identity;

namespace Eyadty_API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Patient")]
public class PatientsController(
    ApplicationDbContext context,
    UserManager<ApplicationUser> userManager) : ControllerBase
{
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
}
