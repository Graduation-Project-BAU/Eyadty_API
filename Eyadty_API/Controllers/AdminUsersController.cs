using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Eyadty_API.Data;
using Eyadty_API.DTOs.Admin;
using Eyadty_API.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Eyadty_API.Controllers;

[ApiController]
[Route("api/admin/users")]
[Authorize(Roles = "Admin")]
public class AdminUsersController(ApplicationDbContext context, UserManager<ApplicationUser> userManager) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetUsers(
        [FromQuery, Range(1, 1000000)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var totalCount = await context.Users.CountAsync(cancellationToken);
        var users = await AccountResponses()
            .OrderBy(u => u.FullName).ThenBy(u => u.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync(cancellationToken);
        return Ok(new { page, pageSize, totalCount, items = users });
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<AdminUserResponseDto>> GetUser(
        string id, CancellationToken cancellationToken)
    {
        var user = await AccountResponses()
            .SingleOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
        {
            return NotFound("Account not found.");
        }

        return Ok(user);
    }

    [HttpPatch("{id}/status")]
    public async Task<IActionResult> UpdateStatus(
        string id, UpdateAccountStatusDto request, CancellationToken cancellationToken)
    {
        var isActive = request.IsActive!.Value;
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await DatabaseLock.AcquireAsync(context, "Eyadty:AccountStatus", cancellationToken, 15000);
        if (!await context.Users.AnyAsync(u => u.Id == actorId && u.IsActive, cancellationToken))
        {
            return Unauthorized();
        }

        if (actorId == id && !isActive)
        {
            return Conflict("You cannot deactivate your own administrator account.");
        }

        var user = await context.Users.AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
        {
            return NotFound("Account not found.");
        }

        if (user.IsActive == isActive)
        {
            return NoContent();
        }

        var concurrencyStamp = Guid.NewGuid().ToString();
        await context.Users.Where(u => u.Id == id && u.IsActive != isActive)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(u => u.IsActive, isActive)
                .SetProperty(u => u.TokenVersion, u => u.TokenVersion + 1)
                .SetProperty(u => u.ConcurrencyStamp, concurrencyStamp),
                cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteAccount(string id, CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (actorId == id)
        {
            return Conflict("You cannot delete your own administrator account.");
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await DatabaseLock.AcquireAsync(context, "Eyadty:AccountStatus", cancellationToken, 15000);
        if (!await context.Users.AnyAsync(u => u.Id == actorId && u.IsActive, cancellationToken))
        {
            return Unauthorized();
        }
        var account = await userManager.FindByIdAsync(id);
        if (account is null) return NotFound("Account not found.");

        var patient = await context.Patients.SingleOrDefaultAsync(p => p.UserId == id, cancellationToken);
        var doctor = await context.Doctors.SingleOrDefaultAsync(d => d.UserId == id, cancellationToken);
        if (patient is not null)
        {
            await DatabaseLock.AcquireAsync(context, $"Eyadty:Appointments:Patient:{patient.Id}", cancellationToken, 5000);
        }
        if (doctor is not null)
        {
            await DatabaseLock.AcquireAsync(context, $"Eyadty:Appointments:Doctor:{doctor.Id}", cancellationToken, 5000);
        }
        var patientId = patient?.Id;
        var doctorId = doctor?.Id;
        if (await context.Appointments.AnyAsync(a =>
            (patientId.HasValue && a.PatientId == patientId.Value) ||
            (doctorId.HasValue && a.DoctorId == doctorId.Value), cancellationToken))
        {
            return Conflict("This account has appointments or clinical records and cannot be deleted. Disable the account instead.");
        }
        try
        {
            if (patient is not null) context.Patients.Remove(patient);
            if (doctor is not null) context.Doctors.Remove(doctor);
            await context.SaveChangesAsync(cancellationToken);
            var result = await userManager.DeleteAsync(account);
            if (!result.Succeeded)
            {
                return Conflict("The account changed or could not be deleted. Refresh and try again.");
            }
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DatabaseErrors.IsForeignKeyViolation(ex))
        {
            return Conflict("This account has related records and cannot be deleted. Disable the account instead.");
        }
        return NoContent();
    }
    private IQueryable<AdminUserResponseDto> AccountResponses() =>
        context.Users.AsNoTracking().Select(u => new AdminUserResponseDto
        {
            Id = u.Id,
            FullName = u.FullName,
            Email = u.Email,
            PhoneNumber = u.PhoneNumber,
            EmailConfirmed = u.EmailConfirmed,
            IsActive = u.IsActive,
            LockoutEnd = u.LockoutEnd,
            Roles = (from membership in context.UserRoles
                     join role in context.Roles on membership.RoleId equals role.Id
                     where membership.UserId == u.Id
                     orderby role.Name
                     select role.Name!).ToList()
        });
}
