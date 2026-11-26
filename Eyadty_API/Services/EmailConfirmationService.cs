using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Eyadty_API.Data;
using Eyadty_API.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Eyadty_API.Services;

public sealed class EmailConfirmationService(
    ApplicationDbContext database,
    UserManager<ApplicationUser> users,
    IEmailConfirmationSender emailSender,
    IConfiguration configuration,
    TimeProvider clock,
    ILogger<EmailConfirmationService> logger)
{
    public async Task RequestAsync(
        string email,
        CancellationToken cancellationToken)
    {
        var userId = await FindUserIdAsync(email, cancellationToken);

        if (userId is null)
        {
            return;
        }

        await using var transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);

        await LockAsync(userId, cancellationToken);

        var user = await users.FindByIdAsync(userId);

        if (user is null ||
            !user.IsActive ||
            user.EmailConfirmed ||
            string.IsNullOrWhiteSpace(user.Email))
        {
            return;
        }

        var now = clock.GetUtcNow().UtcDateTime;

        var challenge = await database.EmailConfirmationChallenges
            .FindAsync([userId], cancellationToken);

        if (challenge is not null)
        {
            var waitingForResend =
                now < challenge.SentAt.AddSeconds(30);

            var hourlyLimitReached =
                now < challenge.SendWindowStartedAt.AddHours(1) &&
                challenge.SendCount >= 5;

            if (waitingForResend || hourlyLimitReached)
            {
                return;
            }
        }

        if (challenge is null)
        {
            challenge = new EmailConfirmationChallenge
            {
                UserId = userId,
                SendWindowStartedAt = now
            };

            database.EmailConfirmationChallenges.Add(challenge);
        }

        if (now >= challenge.SendWindowStartedAt.AddHours(1))
        {
            challenge.SendWindowStartedAt = now;
            challenge.SendCount = 0;
        }

        var code = RandomNumberGenerator
            .GetInt32(0, 1_000_000)
            .ToString("D6", CultureInfo.InvariantCulture);

        challenge.Email = user.Email;
        challenge.CodeHash = HashCode(user, challenge.Email, code);
        challenge.SentAt = now;
        challenge.ExpiresAt = now.AddMinutes(10);
        challenge.FailedAttempts = 0;
        challenge.SendCount++;

        await database.SaveChangesAsync(cancellationToken);

        try
        {
            await emailSender.SendConfirmationAsync(
                challenge.Email,
                code,
                cancellationToken);
        }
        catch (Exception ex) when (
            ex is HttpRequestException or
                InvalidOperationException or
                JsonException or
                FormatException or
                TaskCanceledException)
        {
            logger.LogError(
                "Email confirmation delivery failed ({FailureType}).",
                ex.GetType().Name);

            challenge.CodeHash = string.Empty;

            await database.SaveChangesAsync(CancellationToken.None);
        }

        await transaction.CommitAsync(CancellationToken.None);
    }

    public async Task<IdentityResult> ConfirmAsync(
        string email,
        string code,
        CancellationToken cancellationToken)
    {
        var invalidResult = IdentityResult.Failed(new IdentityError
        {
            Code = "InvalidConfirmationCode",
            Description = "Invalid or expired confirmation code."
        });

        var userId = await FindUserIdAsync(email, cancellationToken);

        if (userId is null)
        {
            return invalidResult;
        }

        await using var transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);

        await LockAsync(userId, cancellationToken);

        var user = await users.FindByIdAsync(userId);

        var challenge = await database.EmailConfirmationChallenges
            .FindAsync([userId], cancellationToken);

        if (user is null ||
            !user.IsActive ||
            user.EmailConfirmed ||
            challenge is null ||
            challenge.CodeHash.Length == 0 ||
            challenge.FailedAttempts >= 5 ||
            clock.GetUtcNow().UtcDateTime >= challenge.ExpiresAt ||
            users.NormalizeEmail(challenge.Email) !=
                users.NormalizeEmail(user.Email))
        {
            return invalidResult;
        }

        var actualHash = HashCode(user, challenge.Email, code);

        var codeMatches = CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(actualHash),
            Encoding.UTF8.GetBytes(challenge.CodeHash));

        if (!codeMatches)
        {
            challenge.FailedAttempts++;

            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return invalidResult;
        }

        var identityToken =
            await users.GenerateEmailConfirmationTokenAsync(user);

        var result = await users.ConfirmEmailAsync(user, identityToken);

        if (!result.Succeeded)
        {
            return result;
        }

        challenge.CodeHash = string.Empty;

        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return IdentityResult.Success;
    }

    private Task<string?> FindUserIdAsync(
        string email,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = users.NormalizeEmail(email.Trim());

        return database.Users
            .AsNoTracking()
            .Where(u => u.NormalizedEmail == normalizedEmail)
            .Select(u => u.Id)
            .SingleOrDefaultAsync(cancellationToken);
    }

    private Task LockAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        var resource = $"Eyadty:Login:{userId}";

        return database.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int;

            EXEC @result = sys.sp_getapplock
                @Resource = {resource},
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = 15000;

            IF @result < 0
                THROW 51000, 'Email confirmation is busy.', 1;
            """, cancellationToken);
    }

    private string HashCode(
        ApplicationUser user,
        string email,
        string code)
    {
        var key = configuration["PasswordReset:HashKey"];

        if (string.IsNullOrWhiteSpace(key) ||
            Encoding.UTF8.GetByteCount(key) < 32)
        {
            throw new InvalidOperationException(
                "Configure PasswordReset:HashKey with at least 32 random bytes.");
        }

        var normalizedEmail = users.NormalizeEmail(email);

        var value =
            $"Eyadty:EmailConfirmation:{user.Id}:" +
            $"{normalizedEmail}:{user.SecurityStamp}:{code}";

        return Convert.ToHexString(
            HMACSHA256.HashData(
                Encoding.UTF8.GetBytes(key),
                Encoding.UTF8.GetBytes(value)));
    }
}