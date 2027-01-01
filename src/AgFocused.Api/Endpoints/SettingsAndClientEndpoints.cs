using AgFocused.Api.AdGuard;
using AgFocused.Api.Contracts;
using AgFocused.Api.Profiles;
using AgFocused.Api.Sessions;
using AgFocused.Api.Settings;

namespace AgFocused.Api.Endpoints;

public static class SettingsAndClientEndpoints
{
    public static void MapSettingsAndClientEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api").RequireAuthorization();

        group.MapGet("/settings", async (
            SettingsService settingsService,
            CancellationToken cancellationToken) =>
            Results.Ok(await settingsService.GetAsync(cancellationToken)));

        group.MapPut("/settings", async (
            SettingsUpdateDto request,
            SettingsService settingsService,
            SessionConfigurationGuard configurationGuard,
            CancellationToken cancellationToken) =>
        {
            var settings = await configurationGuard.RunWhenIdleAsync(
                () => settingsService.UpdateAsync(request, cancellationToken),
                cancellationToken);
            return Results.Ok(settings);
        });

        group.MapPost("/adguard/test", async (
            IAdGuardClient adGuardClient,
            CancellationToken cancellationToken) =>
        {
            await adGuardClient.TestConnectionAsync(cancellationToken);
            return Results.NoContent();
        });

        group.MapGet("/clients", async (
            IAdGuardClient adGuardClient,
            ClientProfileService profileService,
            TimeProvider timeProvider,
            CancellationToken cancellationToken) =>
        {
            var persistentClients = await adGuardClient.GetClientsAsync(cancellationToken);
            var profiles = await profileService.GetManyAsync(
                persistentClients.Select(client => client.Name).ToArray(),
                cancellationToken);
            var clients = persistentClients.Select(client =>
                new ClientDto(
                    client.Name,
                    client.Identifiers,
                    profiles[client.Name])).ToArray();
            return Results.Ok(new ClientListDto(clients, timeProvider.GetUtcNow()));
        });

        group.MapGet("/services", async (
            IAdGuardClient adGuardClient,
            CancellationToken cancellationToken) =>
        {
            var services = await adGuardClient.GetBlockedServicesCatalogAsync(cancellationToken);
            return Results.Ok(services
                .Select(service => new BlockedServiceDto(service.Id, service.Name))
                .OrderBy(service => service.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToArray());
        });

        group.MapPut("/clients/{name}/profile", async (
            string name,
            ClientProfileUpdateDto request,
            ClientProfileService profileService,
            SessionConfigurationGuard configurationGuard,
            CancellationToken cancellationToken) =>
        {
            if (!string.Equals(name, request.ClientName, StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "The profile client name must match the route name.",
                    nameof(request));
            }

            var profile = await configurationGuard.RunWhenIdleAsync(
                () => profileService.SaveAsync(request, cancellationToken),
                cancellationToken);
            return Results.Ok(profile);
        });
    }
}
