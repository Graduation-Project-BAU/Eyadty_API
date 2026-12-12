using Microsoft.AspNetCore.Diagnostics;
using System.Data.Common;

namespace Eyadty_API.Infrastructure;

internal static class ApiErrors
{
    public static Task WriteAsync(HttpContext context, int status)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (status == StatusCodes.Status503ServiceUnavailable)
            context.Response.Headers.RetryAfter = "5";

        return Results.Problem(
            statusCode: status,
            title: status == StatusCodes.Status503ServiceUnavailable
                ? "Service temporarily unavailable"
                : "Unable to complete the request",
            detail: status == StatusCodes.Status503ServiceUnavailable
                ? "The clinic service is temporarily unavailable. Please try again shortly."
                : "We couldn't complete this request. Please try again.",
            extensions: new Dictionary<string, object?> { ["traceId"] = context.TraceIdentifier })
            .ExecuteAsync(context);
    }
}

internal sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception,
        CancellationToken cancellationToken)
    {
        if (context.RequestAborted.IsCancellationRequested &&
            exception is OperationCanceledException or DbException or IOException)
        {
            context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            logger.LogDebug("Request {TraceId} was cancelled by the client.", context.TraceIdentifier);
            return true;
        }

        var status = exception is DbException or TimeoutException
            ? StatusCodes.Status503ServiceUnavailable
            : exception is BadHttpRequestException badRequest
                ? badRequest.StatusCode
                : StatusCodes.Status500InternalServerError;
        logger.LogError(exception, "Request {TraceId} failed with status {StatusCode}.",
            context.TraceIdentifier, status);
        await ApiErrors.WriteAsync(context, status);
        return true;
    }
}
