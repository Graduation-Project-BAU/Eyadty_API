using Eyadty_API.Data;
using Eyadty_API.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Eyadty_API.Security;

internal static class IdentityBootstrap
{
    public static async Task InitializeAsync(IServiceProvider services, IConfiguration configuration)
    {
        await using var scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

        await using var transaction = await database.Database.BeginTransactionAsync();
        await database.Database.ExecuteSqlRawAsync("""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = 'Eyadty:IdentityBootstrap',
                @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
            IF @result < 0 THROW 51000, 'Identity initialization is busy.', 1;
            """);

        foreach (var role in new[] { "Admin", "Doctor", "Patient" })
        {
            if (!await roles.RoleExistsAsync(role))
            {
                EnsureSucceeded(await roles.CreateAsync(new IdentityRole(role)));
            }
        }

        var email = configuration["BootstrapAdmin:Email"]?.Trim();
        var password = configuration["BootstrapAdmin:Password"];
        var hasAdmin = await (from membership in database.UserRoles
                              join role in database.Roles on membership.RoleId equals role.Id
                              where role.NormalizedName == "ADMIN"
                              select membership.UserId).AnyAsync();

        if (!hasAdmin && (!string.IsNullOrEmpty(email) || !string.IsNullOrEmpty(password)))
        {
            if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
            {
                throw new InvalidOperationException("Set both BootstrapAdmin:Email and BootstrapAdmin:Password.");
            }

            if (await users.FindByEmailAsync(email) is not null)
            {
                throw new InvalidOperationException("Use an unused email for the first administrator.");
            }

            var admin = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = configuration["BootstrapAdmin:FullName"]?.Trim() ?? "Administrator"
            };
            EnsureSucceeded(await users.CreateAsync(admin, password));
            EnsureSucceeded(await users.AddToRoleAsync(admin, "Admin"));
        }

        await transaction.CommitAsync();
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join(", ", result.Errors.Select(e => e.Description)));
        }
    }
}
