using AgFocused.Api.AdGuard;
using AgFocused.Api.Sessions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace AgFocused.Api.Security;

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (statusCode, title) = exception switch
        {
            StopConfirmationTooEarlyException =>
                (StatusCodes.Status409Conflict, "Stop confirmation is not available yet."),
            AdGuardIntegrationException or FocusMutationException =>
                (StatusCodes.Status502BadGateway, "AdGuard Home operation failed."),
            KeyNotFoundException =>
                (StatusCodes.Status404NotFound, "Requested resource was not found."),
            ArgumentException =>
                (StatusCodes.Status400BadRequest, "Request validation failed."),
            InvalidOperationException =>
                (StatusCodes.Status409Conflict, "Request conflicts with current state."),
            _ => (0, string.Empty)
        };
        if (statusCode == 0)
        {
            return false;
        }

        logger.LogWarning(exception, "API request failed with status {StatusCode}.", statusCode);
        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = exception.Message,
            Instance = httpContext.Request.Path
        };
        if (exception is StopConfirmationTooEarlyException tooEarly)
        {
            problem.Extensions["confirmAvailableAt"] = tooEarly.AvailableAt;
        }

        httpContext.Response.StatusCode = statusCode;
        httpContext.Response.ContentType = "application/problem+json";
        await httpContext.Response.WriteAsJsonAsync(
            problem,
            cancellationToken: cancellationToken);
        return true;
    }
}
