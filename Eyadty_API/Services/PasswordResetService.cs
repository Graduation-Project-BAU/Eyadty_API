using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Eyadty_API.Data;
using Eyadty_API.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Eyadty_API.Services;

public sealed class PasswordResetService(
    ApplicationDbContext database,
    UserManager<ApplicationUser> users,
    IPasswordResetEmailSender emailSender,
    IConfiguration configuration,
    TimeProvider clock,
    ILogger<PasswordResetService> logger)
{
    public async Task RequestAsync(string email, CancellationToken cancellationToken)
    {
        var id = await FindUserIdAsync(email, cancellationToken);
        if (id is null) return;

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        await LockAsync(id, cancellationToken);
        var user = await users.FindByIdAsync(id);
        if (user is null || !user.IsActive) return;

        var now = clock.GetUtcNow().UtcDateTime;
        var challenge = await database.PasswordResetChallenges.FindAsync([id], cancellationToken);
        if (challenge is not null &&
            (now < challenge.SentAt.AddMinutes(1) ||
             (now < challenge.SendWindowStartedAt.AddHours(1) && challenge.SendCount >= 5))) return;

        if (challenge is null)
        {
            challenge = new PasswordResetChallenge { UserId = id, SendWindowStartedAt = now };
            database.PasswordResetChallenges.Add(challenge);
        }
        if (now >= challenge.SendWindowStartedAt.AddHours(1))
        {
            challenge.SendWindowStartedAt = now;
            challenge.SendCount = 0;
        }

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        challenge.CodeHash = HashCode(user, code);
        challenge.SentAt = now;
        challenge.ExpiresAt = now.AddMinutes(10);
        challenge.FailedAttempts = 0;
        challenge.SendCount++;
        await database.SaveChangesAsync(cancellationToken);
        try
        {
            // Keep the per-account lock until delivery: concurrent resends cannot replace this code.
            await emailSender.SendAsync(user.Email!, code, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or
            System.Text.Json.JsonException or FormatException or TaskCanceledException)
        {
            // Do not log provider response bodies, codes, addresses, or credentials.
            logger.LogError("Password reset email delivery failed ({FailureType}).", ex.GetType().Name);
            // Persist the send budget even on provider failure, but do not allow an undelivered code.
            challenge.CodeHash = string.Empty;
            await database.SaveChangesAsync(CancellationToken.None);
        }
        await transaction.CommitAsync(CancellationToken.None);
    }

    public async Task<IdentityResult> ResetAsync(
        string email, string code, string newPassword, CancellationToken cancellationToken)
    {
        var invalid = IdentityResult.Failed(new IdentityError
        {
            Code = "InvalidResetCode", Description = "Invalid or expired verification code."
        });
        var id = await FindUserIdAsync(email, cancellationToken);
        if (id is null) return invalid;

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        await LockAsync(id, cancellationToken);
        var user = await users.FindByIdAsync(id);
        var challenge = await database.PasswordResetChallenges.FindAsync([id], cancellationToken);
        if (user is null || !user.IsActive || challenge is null ||
            challenge.CodeHash.Length == 0 || challenge.FailedAttempts >= 5 ||
            clock.GetUtcNow().UtcDateTime >= challenge.ExpiresAt) return invalid;

        var actual = HashCode(user, code);
        if (!CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(actual), Encoding.UTF8.GetBytes(challenge.CodeHash)))
        {
            challenge.FailedAttempts++;
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return invalid;
        }

        var identityToken = await users.GeneratePasswordResetTokenAsync(user);
        var result = await users.ResetPasswordAsync(user, identityToken, newPassword);
        if (!result.Succeeded) return result;

        // The password, consumed code, and JWT revocation must commit together.
        challenge.CodeHash = string.Empty;
        await database.SaveChangesAsync(cancellationToken);
        await database.Users.Where(u => u.Id == id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(u => u.TokenVersion, u => u.TokenVersion + 1)
                .SetProperty(u => u.AccessFailedCount, 0)
                .SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return IdentityResult.Success;
    }

    private Task<string?> FindUserIdAsync(string email, CancellationToken cancellationToken)
    {
        var normalized = users.NormalizeEmail(email.Trim());
        return database.Users.AsNoTracking().Where(u => u.NormalizedEmail == normalized)
            .Select(u => u.Id).SingleOrDefaultAsync(cancellationToken);
    }

    private Task LockAsync(string id, CancellationToken cancellationToken)
    {
        // Share the login lock so reset cannot race failed-attempt counters or a successful login.
        var resource = $"Eyadty:Login:{id}";
        return database.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = {resource},
                @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
            IF @result < 0 THROW 51000, 'Password recovery is busy.', 1;
            """, cancellationToken);
    }

    private string HashCode(ApplicationUser user, string code)
    {
        var key = configuration["PasswordReset:HashKey"];
        if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32)
            throw new InvalidOperationException("Configure PasswordReset:HashKey with at least 32 random bytes.");
        // Bind codes to the current password security stamp; a password change invalidates old codes.
        return Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key),
            Encoding.UTF8.GetBytes($"Eyadty:PasswordReset:{user.Id}:{user.SecurityStamp}:{code}")));
    }
}
