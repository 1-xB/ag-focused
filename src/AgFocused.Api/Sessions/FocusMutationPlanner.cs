using System.Text.Json;
using System.Text.Json.Nodes;
using AgFocused.Api.AdGuard;

namespace AgFocused.Api.Sessions;

public sealed class FocusMutationPlanner(IAdGuardClient adGuardClient)
{
    public async Task<FocusMutationPlan> CreatePlanAsync(
        Guid sessionId,
        DateTimeOffset startedAt,
        DateTimeOffset endsAt,
        IReadOnlyList<FocusClientSelection> selections,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selections);
        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("Session ID cannot be empty.", nameof(sessionId));
        }

        if (startedAt.Offset != TimeSpan.Zero
            || endsAt.Offset != TimeSpan.Zero
            || endsAt <= startedAt)
        {
            throw new ArgumentException("Session times must be UTC and end after they start.");
        }

        if (selections.Count == 0)
        {
            throw new ArgumentException("At least one client must be selected.", nameof(selections));
        }

        if (selections.Any(selection => string.IsNullOrWhiteSpace(selection.ClientName)))
        {
            throw new ArgumentException("Client names cannot be empty.", nameof(selections));
        }

        if (selections.Select(selection => selection.ClientName)
            .Distinct(StringComparer.Ordinal)
            .Count() != selections.Count)
        {
            throw new ArgumentException("A client can only be selected once.", nameof(selections));
        }

        foreach (var selection in selections)
        {
            ArgumentNullException.ThrowIfNull(selection.Services);
            ArgumentNullException.ThrowIfNull(selection.CustomDomains);
            if (selection.Services.Any(string.IsNullOrWhiteSpace))
            {
                throw new ArgumentException(
                    $"Service identifiers cannot be empty for client '{selection.ClientName}'.",
                    nameof(selections));
            }

            if (selection.YoutubeNoFeed
                && selection.Services.Contains("youtube", StringComparer.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    $"YouTube cannot be fully blocked when 'YouTube without feed' is enabled for client '{selection.ClientName}'.",
                    nameof(selections));
            }
        }

        var clients = await adGuardClient.GetClientsAsync(cancellationToken);
        var clientsByName = clients.ToDictionary(client => client.Name, StringComparer.Ordinal);
        var selectedClients = selections.Select(selection =>
        {
            if (!clientsByName.TryGetValue(selection.ClientName, out var client))
            {
                throw new KeyNotFoundException(
                    $"Persistent AdGuard client '{selection.ClientName}' was not found.");
            }

            if (client.UseGlobalBlockedServices is null)
            {
                throw new InvalidDataException(
                    $"AdGuard Home did not report blocked-service mode for client '{selection.ClientName}'.");
            }

            return (Selection: selection, Client: client);
        }).ToArray();

        var usesGlobalBlockedServices = selectedClients.Any(
            item => item.Client.UseGlobalBlockedServices == true);
        var globalBlockedServices = usesGlobalBlockedServices
            ? await adGuardClient.GetGlobalBlockedServicesAsync(cancellationToken)
            : new AdGuardBlockedServicesInfo([], null);
        var clientPlans = selectedClients.Select(item =>
        {
            var useGlobalBlockedServices = item.Client.UseGlobalBlockedServices
                ?? throw new InvalidDataException(
                    $"AdGuard Home did not report blocked-service mode for client '{item.Selection.ClientName}'.");
            var baselineServices = useGlobalBlockedServices
                ? globalBlockedServices.Ids
                : item.Client.BlockedServices;
            var plannedServices = MergeServices(baselineServices, item.Selection.Services);
            var addedServices = item.Selection.Services
                .Where(service => !baselineServices.Contains(service, StringComparer.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var plannedData = JsonNode.Parse(item.Client.RawData.GetRawText()) as JsonObject
                ?? throw new InvalidDataException(
                    $"AdGuard client '{item.Client.Name}' did not contain a JSON object.");
            plannedData["use_global_blocked_services"] = false;
            plannedData["blocked_services"] = JsonSerializer.SerializeToNode(plannedServices);
            plannedData["blocked_services_schedule"] = null;

            return new ClientMutationPlan(
                item.Client.Name,
                item.Client.RawData,
                ToJsonElement(plannedData),
                useGlobalBlockedServices,
                item.Client.BlockedServices,
                item.Client.BlockedServicesSchedule,
                addedServices,
                plannedServices);
        }).ToArray();

        var originalRules = await adGuardClient.GetUserRulesAsync(cancellationToken);
        SessionRuleBlock.EnsureNoMarkers(originalRules);
        var generatedRules = selectedClients
            .SelectMany(item => item.Selection.CustomDomains.Select(domain =>
                DomainRuleBuilder.Build(item.Client.Name, domain)))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var plannedRules = SessionRuleBlock.Append(originalRules, generatedRules);

        return new FocusMutationPlan(
            sessionId,
            startedAt,
            endsAt,
            clientPlans,
            originalRules,
            plannedRules,
            generatedRules,
            globalBlockedServices.Ids);
    }

    private static IReadOnlyList<string> MergeServices(
        IReadOnlyList<string> baseline,
        IReadOnlyList<string> additions)
    {
        var services = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var service in baseline.Concat(additions))
        {
            if (seen.Add(service))
            {
                services.Add(service);
            }
        }

        return services;
    }

    private static JsonElement ToJsonElement(JsonObject value)
    {
        using var document = JsonDocument.Parse(value.ToJsonString());
        return document.RootElement.Clone();
    }
}
