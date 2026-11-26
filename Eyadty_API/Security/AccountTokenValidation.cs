using System.Globalization;
using System.Security.Claims;
using Eyadty_API.Data;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;

namespace Eyadty_API.Security;

internal static class AccountTokenValidation
{
    public static async Task ValidateAsync(TokenValidatedContext context)
    {
        var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var database = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
        var account = await database.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.IsActive, u.EmailConfirmed, u.TokenVersion })
            .SingleOrDefaultAsync(context.HttpContext.RequestAborted);

        // Tokens issued before account activation was introduced belong to version zero.
        var versionClaim = context.Principal?.FindFirstValue("token_version") ?? "0";
        if (account is null || !account.IsActive || !account.EmailConfirmed ||
            !int.TryParse(versionClaim, NumberStyles.None, CultureInfo.InvariantCulture, out var version) ||
            version != account.TokenVersion)
        {
            context.Fail("The account is unavailable or the token is no longer valid.");
        }
    }
}
