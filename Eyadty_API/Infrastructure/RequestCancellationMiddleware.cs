using System.Data.Common;

namespace Eyadty_API.Infrastructure;

internal sealed class RequestCancellationMiddleware(
    RequestDelegate next, ILogger<RequestCancellationMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception exception) when (
            context.RequestAborted.IsCancellationRequested &&
            exception is DbException or OperationCanceledException or IOException)
        {
            // SqlClient can throw SqlException when a browser cancels an in-flight query.
            // Handle this before the exception pipeline records it as a service failure.
            if (!context.Response.HasStarted)
                context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;

            logger.LogDebug("Request {TraceId} was cancelled by the client.", context.TraceIdentifier);
        }
    }
}
