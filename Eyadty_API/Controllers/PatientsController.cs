using System.Security.Claims;
using Eyadty_API.Data;
using Eyadty_API.DTOs.Patients;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Eyadty_API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Patient")]
public class PatientsController(ApplicationDbContext context) : ControllerBase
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
}
