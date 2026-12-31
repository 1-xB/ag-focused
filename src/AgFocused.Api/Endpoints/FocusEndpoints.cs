using AgFocused.Api.Sessions;

namespace AgFocused.Api.Endpoints;

public static class FocusEndpoints
{
    public static void MapFocusEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api").RequireAuthorization();

        group.MapGet("/status", async (
            FocusSessionControlService controlService,
            CancellationToken cancellationToken) =>
            Results.Ok(await controlService.GetStatusAsync(cancellationToken)));

        group.MapPost("/focus/start", async (
            FocusStartRequest request,
            FocusSessionLifecycleService lifecycleService,
            FocusSessionControlService controlService,
            CancellationToken cancellationToken) =>
        {
            await lifecycleService.StartAsync(
                TimeSpan.FromMinutes(request.DurationMinutes),
                request.Clients,
                cancellationToken);
            return Results.Ok(await controlService.GetStatusAsync(cancellationToken));
        });

        group.MapPost("/focus/stop-request", async (
            FocusSessionControlService controlService,
            CancellationToken cancellationToken) =>
            Results.Ok(await controlService.RequestStopAsync(cancellationToken)));

        group.MapPost("/focus/stop-cancel", async (
            FocusSessionControlService controlService,
            CancellationToken cancellationToken) =>
            Results.Ok(await controlService.CancelStopAsync(cancellationToken)));

        group.MapPost("/focus/stop-confirm", async (
            FocusSessionControlService controlService,
            CancellationToken cancellationToken) =>
        {
            await controlService.ConfirmStopAsync(cancellationToken);
            return Results.NoContent();
        });
    }
}
