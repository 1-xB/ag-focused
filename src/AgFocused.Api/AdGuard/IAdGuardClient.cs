using System.Text.Json;

namespace AgFocused.Api.AdGuard;

public interface IAdGuardClient
{
    Task TestConnectionAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AdGuardClientInfo>> GetClientsAsync(
        CancellationToken cancellationToken = default);

    Task<AdGuardClientInfo?> GetClientAsync(
        string clientName,
        CancellationToken cancellationToken = default);

    Task<AdGuardBlockedServicesInfo> GetGlobalBlockedServicesAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AdGuardServiceInfo>> GetBlockedServicesCatalogAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetUserRulesAsync(
        CancellationToken cancellationToken = default);

    Task UpdateClientAsync(
        string clientName,
        JsonElement clientData,
        CancellationToken cancellationToken = default);

    Task SetUserRulesAsync(
        IReadOnlyList<string> rules,
        CancellationToken cancellationToken = default);
}
