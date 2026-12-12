using System.Globalization;
using System.Data.Common;
using System.Security.Claims;
using Eyadty_API.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace Eyadty_API.Security;

internal static class AccountTokenValidation
{
    private static readonly object UnavailableKey = new();

    public static async Task ValidateAsync(TokenValidatedContext context)
    {
        var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        // Tokens issued before account activation was introduced belong to version zero.
        var versionClaim = context.Principal?.FindFirstValue("token_version") ?? "0";
        if (string.IsNullOrWhiteSpace(userId) ||
            !int.TryParse(versionClaim, NumberStyles.None, CultureInfo.InvariantCulture, out var version))
        {
            context.Fail("The token does not identify a valid account.");
            return;
        }

        var aborted = context.HttpContext.RequestAborted;
        if (aborted.IsCancellationRequested)
        {
            context.NoResult();
            return;
        }

        AccountTokenState? account;
        try
        {
            var store = context.HttpContext.RequestServices.GetRequiredService<IAccountTokenStore>();
            account = await store.FindAsync(userId, aborted);
        }
        catch (Exception exception) when (exception is DbException or OperationCanceledException or TimeoutException)
        {
            var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                .CreateLogger(typeof(AccountTokenValidation));
            if (aborted.IsCancellationRequested)
            {
                // SqlClient can report an aborted command as SqlException rather than cancellation.
                logger.LogDebug("Account verification was cancelled for request {TraceId}.",
                    context.HttpContext.TraceIdentifier);
                context.NoResult();
            }
            else
            {
                logger.LogError(exception, "Account verification failed for request {TraceId}.",
                    context.HttpContext.TraceIdentifier);
                context.HttpContext.Items[UnavailableKey] = true;
                context.Fail("Account verification is temporarily unavailable.");
            }
            return;
        }

        if (account is null || !account.IsActive || !account.EmailConfirmed || version != account.TokenVersion)
        {
            context.Fail("The account is unavailable or the token is no longer valid.");
        }
    }

    public static Task ChallengeAsync(JwtBearerChallengeContext context)
    {
        if (context.HttpContext.RequestAborted.IsCancellationRequested)
        {
            context.HandleResponse();
            context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            return Task.CompletedTask;
        }
        if (context.HttpContext.Items.ContainsKey(UnavailableKey))
        {
            context.HandleResponse();
            return ApiErrors.WriteAsync(context.HttpContext, StatusCodes.Status503ServiceUnavailable);
        }
        return Task.CompletedTask;
    }
}
