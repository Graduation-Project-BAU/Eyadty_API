using Eyadty_API.Data;
using Eyadty_API.DTOs.Auth;
using Eyadty_API.Models;
using Eyadty_API.Services;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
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
        public async Task<IActionResult> Register(
            [FromBody] RegisterRequestDto request,
            [FromServices] EmailConfirmationService emailConfirmation,
            [FromServices] ILogger<AuthController> logger,
            CancellationToken cancellationToken)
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

            await using (var transaction =
                await _context.Database.BeginTransactionAsync(cancellationToken))
            {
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
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            try
            {
                await emailConfirmation.RequestAsync(email, cancellationToken);
            }
            catch (Exception ex) when (
                ex is SqlException or
                    InvalidOperationException or
                    HttpRequestException or
                    OperationCanceledException)
            {
                logger.LogError(
                    "Registration email confirmation could not be processed ({FailureType}).",
                    ex.GetType().Name);
            }

            return StatusCode(StatusCodes.Status201Created, new
            {
                message =
                    "Registration successful. Confirm your email before signing in. " +
                    "If no code arrives, request another confirmation code.",
                requiresEmailConfirmation = true
            });
        }

        [HttpPost("request-email-confirmation")]
        [AllowAnonymous]
        [EnableRateLimiting("password-recovery")]
        public async Task<IActionResult> RequestEmailConfirmation(
    [FromBody] RequestEmailConfirmationDto request,
    [FromServices] EmailConfirmationService emailConfirmation,
    CancellationToken cancellationToken)
        {
            try
            {
                await emailConfirmation.RequestAsync(
                    request.Email,
                    cancellationToken);
            }
            catch (SqlException ex) when (ex.Number == 51000)
            {
                // Keep the response consistent without exposing account activity.
            }

            return Ok(new
            {
                message =
                    "If the account is eligible, a confirmation code will be sent. " +
                    "Please wait 30 seconds before requesting another code."
            });
        }

        [HttpPost("confirm-email")]
        [AllowAnonymous]
        [EnableRateLimiting("password-recovery")]
        public async Task<IActionResult> ConfirmEmail(
            [FromBody] ConfirmEmailRequestDto request,
            [FromServices] EmailConfirmationService emailConfirmation,
            CancellationToken cancellationToken)
        {
            try
            {
                var result = await emailConfirmation.ConfirmAsync(
                    request.Email,
                    request.Code,
                    cancellationToken);

                if (!result.Succeeded)
                {
                    return BadRequest(result.Errors);
                }

                return NoContent();
            }
            catch (SqlException ex) when (ex.Number == 51000)
            {
                return Problem(
                    "Email confirmation is temporarily busy. Try again.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        }
        [HttpPost("forgot-password")]
        [AllowAnonymous]
        [EnableRateLimiting("password-recovery")]
        public async Task<IActionResult> ForgotPassword(
            [FromBody] ForgotPasswordRequestDto request,
            [FromServices] PasswordResetService passwordReset,
            CancellationToken cancellationToken)
        {
            try
            {
                await passwordReset.RequestAsync(request.Email, cancellationToken);
            }
            catch (SqlException ex) when (ex.Number == 51000)
            {
                // Match the normal response instead of disclosing account activity.
            }
            return Ok(new { message = "If the account is eligible, a verification code will be sent. Please wait before requesting another code." });
        }

        [HttpPost("reset-password")]
        [AllowAnonymous]
        [EnableRateLimiting("password-recovery")]
        public async Task<IActionResult> ResetPassword(
            [FromBody] ResetPasswordRequestDto request,
            [FromServices] PasswordResetService passwordReset,
            CancellationToken cancellationToken)
        {
            try
            {
                var result = await passwordReset.ResetAsync(
                    request.Email, request.Code, request.NewPassword, cancellationToken);
                return result.Succeeded ? NoContent() : BadRequest(result.Errors);
            }
            catch (SqlException ex) when (ex.Number == 51000)
            {
                return Problem("Password recovery is busy. Try again.", statusCode: 503);
            }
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
        [HttpPost("logout-all")]
        [Authorize]
        public async Task<IActionResult> LogoutAll(
    CancellationToken cancellationToken)
        {
            var userId = _userManager.GetUserId(User);
            var versionClaim = User.FindFirstValue("token_version") ?? "0";

            if (userId is null ||
                !int.TryParse(
                    versionClaim,
                    System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var tokenVersion))
            {
                return Unauthorized();
            }

            var concurrencyStamp = Guid.NewGuid().ToString();

            var updatedCount = await _context.Users
                .Where(u =>
                    u.Id == userId &&
                    u.IsActive &&
                    u.TokenVersion == tokenVersion)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(u => u.TokenVersion, u => u.TokenVersion + 1)
                    .SetProperty(u => u.ConcurrencyStamp, concurrencyStamp),
                    cancellationToken);

            if (updatedCount == 0)
            {
                return Unauthorized();
            }

            return NoContent();
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login(
            [FromBody] LoginRequestDto request,
            [FromServices] IConfiguration configuration,
            [FromServices] SignInManager<ApplicationUser> signInManager,
            CancellationToken cancellationToken)
        {
            var email = request.Email.Trim();
            var normalizedEmail = _userManager.NormalizeEmail(email);
            var userId = await _context.Users.AsNoTracking()
                .Where(u => u.NormalizedEmail == normalizedEmail)
                .Select(u => u.Id)
                .SingleOrDefaultAsync(cancellationToken);

            if (userId is null)
            {
                return Unauthorized(new { message = "Invalid credentials or account temporarily unavailable." });
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync(cancellationToken);
            var lockResource = $"Eyadty:Login:{userId}";
            try
            {
                // Serialize attempts so concurrent failures cannot lose increments to the Identity counter.
                await _context.Database.ExecuteSqlInterpolatedAsync($"""
                    DECLARE @result int;
                    EXEC @result = sys.sp_getapplock @Resource = {lockResource},
                        @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
                    IF @result < 0 THROW 51000, 'Login attempts are busy.', 1;
                    """, cancellationToken);
            }
            catch (SqlException ex) when (ex.Number == 51000)
            {
                return Problem("Login is temporarily busy. Try again.", statusCode: 503);
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user is null || !user.IsActive)
            {
                return Unauthorized(new { message = "Invalid credentials or account temporarily unavailable." });
            }

            var result = await signInManager.CheckPasswordSignInAsync(
                user, request.Password, lockoutOnFailure: true);

            // Commit failed-attempt counters and lockout timestamps as well as successful resets.
            await transaction.CommitAsync(cancellationToken);
            if (result.IsNotAllowed)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    message = "Confirm your email before signing in.",
                    requiresEmailConfirmation = true
                });
            }

            if (!result.Succeeded)
            {
                return Unauthorized(new { message = "Invalid credentials or account temporarily unavailable." });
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
