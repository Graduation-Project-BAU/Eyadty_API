using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Eyadty_API.Data;
using Eyadty_API.DTOs.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Eyadty_API.Controllers;

[ApiController]
[Route("api/admin/users")]
[Authorize(Roles = "Admin")]
public class AdminUsersController(ApplicationDbContext context) : ControllerBase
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
        await context.Database.ExecuteSqlRawAsync("""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = 'Eyadty:AccountStatus',
                @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
            IF @result < 0 THROW 51000, 'Account updates are busy.', 1;
            """, cancellationToken);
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
