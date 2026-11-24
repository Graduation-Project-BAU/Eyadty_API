using Eyadty_API.Data;
using Eyadty_API.DTOs.Auth;
using Eyadty_API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace Eyadty_API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;

        public AuthController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager)
        {
            _context = context;
            _userManager = userManager;
            _roleManager = roleManager;
        }

        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterRequestDto request)
        {
            const string patientRole = "Patient";
            var email = request.Email.Trim();

            if (await _userManager.FindByEmailAsync(email) is not null)
            {
                return Conflict("Email is already registered.");
            }

            if (!await _roleManager.RoleExistsAsync(patientRole))
            {
                return Problem("Patient role is not configured.");
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            var user = new ApplicationUser
            {
                FullName = request.FullName.Trim(),
                Email = email,
                UserName = email
            };

            var createResult = await _userManager.CreateAsync(user, request.Password);

            if (!createResult.Succeeded)
            {
                return BadRequest(createResult.Errors);
            }

            var roleResult = await _userManager.AddToRoleAsync(user, patientRole);

            if (!roleResult.Succeeded)
            {
                return Problem("Could not assign the Patient role.");
            }
            var patient = new Patient
            {
                UserId = user.Id,
                DateOfBirth = request.DateOfBirth!.Value

            };
            _context.Patients.Add(patient);
            await _context.SaveChangesAsync();

            await transaction.CommitAsync();

            return StatusCode(201, new { message = "Registration successful." });
        }

        [HttpPost("change-password")]
        [Authorize]
        public async Task<IActionResult> ChangePassword(
            [FromBody] ChangePasswordRequestDto request,
            CancellationToken cancellationToken)
        {
            var userId = _userManager.GetUserId(User);
            if (userId is null)
            {
                return Unauthorized();
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync(cancellationToken);

            var user = await _userManager.FindByIdAsync(userId);
            var tokenVersion = User.FindFirstValue("token_version") ?? "0";
            if (user is null || !user.IsActive ||
                tokenVersion != user.TokenVersion.ToString(
                    System.Globalization.CultureInfo.InvariantCulture))
            {
                return Unauthorized();
            }

            var result = await _userManager.ChangePasswordAsync(
                user, request.CurrentPassword, request.NewPassword);

            if (!result.Succeeded)
            {
                return BadRequest(result.Errors);
            }

            await _context.Users.Where(u => u.Id == userId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(u => u.TokenVersion, u => u.TokenVersion + 1),
                    cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return NoContent();
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login(
            [FromBody] LoginRequestDto request,
            [FromServices] IConfiguration configuration)
        {
            var email = request.Email.Trim();
            var user = await _userManager.FindByEmailAsync(email);

            if (user is null || !user.IsActive ||
                !await _userManager.CheckPasswordAsync(user, request.Password))
            {
                return Unauthorized(new { message = "Invalid email or password." });
            }

            var roles = await _userManager.GetRolesAsync(user);
            var role = roles.FirstOrDefault();

            if (role is null)
            {
                return StatusCode(403, new { message = "No role assigned to this account." });
            }

            var signingKey = configuration["ApiSettings:SigningKey"];

            if (string.IsNullOrWhiteSpace(signingKey))
            {
                return Problem("JWT signing key is not configured.");
            }

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey));
            var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: "Eyadty_API",
                audience: "Eyadty",
                claims:
                [
                    new Claim(ClaimTypes.NameIdentifier, user.Id),
                    new Claim(ClaimTypes.Role, role),
                    new Claim("token_version", user.TokenVersion.ToString(
                        System.Globalization.CultureInfo.InvariantCulture))
                ],
                expires: DateTime.UtcNow.AddHours(1),
                signingCredentials: credentials);

            return Ok(new LoginResponseDto
            {
                Token = new JwtSecurityTokenHandler().WriteToken(token),
                Role = role
            });
        }
    }
}
