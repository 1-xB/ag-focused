using System.Net.Http.Headers;
using AgFocused.Api.Contracts;
using AgFocused.Api.Security;

namespace AgFocused.Api.Endpoints;

public static class ExtensionEndpoints
{
    public static void MapExtensionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var adminGroup = endpoints.MapGroup("/api/extension").RequireAuthorization();

        adminGroup.MapPost("/token", async (
            ExtensionTokenRequest request,
            ExtensionTokenService tokenService,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            httpContext.Response.Headers.CacheControl = "no-store";
            var token = await tokenService.RotateAsync(request.ClientName, cancellationToken);
            return Results.Ok(token);
        });

        adminGroup.MapGet("/token/{clientName}", async (
            string clientName,
            ExtensionTokenService tokenService,
            CancellationToken cancellationToken) =>
            Results.Ok(await tokenService.GetInfoAsync(clientName, cancellationToken)));

        adminGroup.MapDelete("/token/{clientName}", async (
            string clientName,
            ExtensionTokenService tokenService,
            CancellationToken cancellationToken) =>
        {
            var revoked = await tokenService.RevokeAsync(clientName, cancellationToken);
            return revoked ? Results.NoContent() : Results.NotFound();
        });

        endpoints.MapGet("/api/extension/status", async (
            HttpRequest request,
            HttpContext httpContext,
            ExtensionTokenService tokenService,
            CancellationToken cancellationToken) =>
        {
            httpContext.Response.Headers.CacheControl = "no-store";
            if (!AuthenticationHeaderValue.TryParse(
                    request.Headers.Authorization,
                    out var authorization)
                || !string.Equals(
                    authorization.Scheme,
                    "Bearer",
                    StringComparison.OrdinalIgnoreCase))
            {
                return Results.Unauthorized();
            }

            var status = await tokenService.GetStatusAsync(
                authorization.Parameter ?? string.Empty,
                cancellationToken);
            return status is null ? Results.Unauthorized() : Results.Ok(status);
        });
    }
}
