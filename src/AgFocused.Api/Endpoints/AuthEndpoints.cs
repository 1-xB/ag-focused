using System.Security.Claims;
using AgFocused.Api.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.RateLimiting;

namespace AgFocused.Api.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/auth");

        group.MapGet("/status", async (
            AdminAuthenticationService authService,
            CancellationToken cancellationToken) =>
            Results.Ok(new AdminAuthStatusDto(
                SetupRequired: !await authService.IsConfiguredAsync(cancellationToken))));

        group.MapPost("/setup", async (
            AdminPasswordRequest request,
            AdminAuthenticationService authService,
            CancellationToken cancellationToken) =>
        {
            var configured = await authService.SetupAsync(request.Password, cancellationToken);
            return configured
                ? Results.NoContent()
                : Results.Conflict(new { error = "Administrator password is already configured." });
        });

        group.MapPost("/login", async (
            AdminPasswordRequest request,
            AdminAuthenticationService authService,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (!await authService.IsConfiguredAsync(cancellationToken))
            {
                return Results.Conflict(new { error = "Administrator password has not been configured." });
            }

            if (!await authService.VerifyPasswordAsync(request.Password, cancellationToken))
            {
                return Results.Unauthorized();
            }

            var identity = new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, "admin"),
                    new Claim(ClaimTypes.Name, "admin")
                ],
                CookieAuthenticationDefaults.AuthenticationScheme);
            await httpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity),
                new AuthenticationProperties
                {
                    IsPersistent = true,
                    AllowRefresh = true
                });
            return Results.NoContent();
        }).RequireRateLimiting("login");

        group.MapPost("/logout", async (HttpContext httpContext) =>
        {
            await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        }).RequireAuthorization();
    }
}
