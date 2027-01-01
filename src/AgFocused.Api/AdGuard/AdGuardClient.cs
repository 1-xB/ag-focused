using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AgFocused.Api.Settings;

namespace AgFocused.Api.AdGuard;

public sealed class AdGuardClient(
    HttpClient httpClient,
    IAdGuardSettingsProvider settingsProvider) : IAdGuardClient
{
    public async Task TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        using var request = await CreateRequestAsync(
            HttpMethod.Get,
            "control/status",
            cancellationToken);
        using var response = await SendAsync(request, "GET /control/status", cancellationToken);
    }

    public async Task<IReadOnlyList<AdGuardClientInfo>> GetClientsAsync(
        CancellationToken cancellationToken = default)
    {
        var root = await GetJsonAsync(
            "control/clients",
            "GET /control/clients",
            cancellationToken);
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("clients", out var clients)
            || clients.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException(
                "AdGuard Home returned an invalid clients response: the 'clients' list is missing.");
        }

        return clients.EnumerateArray().Select(ParseClient).ToArray();
    }

    public async Task<AdGuardClientInfo?> GetClientAsync(
        string clientName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientName);

        var clients = await GetClientsAsync(cancellationToken);
        return clients.SingleOrDefault(client =>
            string.Equals(client.Name, clientName, StringComparison.Ordinal));
    }

    public async Task<AdGuardBlockedServicesInfo> GetGlobalBlockedServicesAsync(
        CancellationToken cancellationToken = default)
    {
        var root = await GetJsonAsync(
            "control/blocked_services/get",
            "GET /control/blocked_services/get",
            cancellationToken);
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("ids", out var ids)
            || ids.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException(
                "AdGuard Home returned an invalid global blocked-services response.");
        }

        JsonElement? schedule = null;
        if (root.TryGetProperty("schedule", out var value)
            && value.ValueKind != JsonValueKind.Null)
        {
            if (value.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException(
                    "AdGuard Home returned an invalid global blocked-services schedule.");
            }

            schedule = value.Clone();
        }

        return new AdGuardBlockedServicesInfo(ParseStringArray(ids, "ids"), schedule);
    }

    public async Task<IReadOnlyList<AdGuardServiceInfo>> GetBlockedServicesCatalogAsync(
        CancellationToken cancellationToken = default)
    {
        var root = await GetJsonAsync(
            "control/blocked_services/all",
            "GET /control/blocked_services/all",
            cancellationToken);
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("blocked_services", out var services)
            || services.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException(
                "AdGuard Home returned an invalid blocked-services catalog.");
        }

        var catalog = new List<AdGuardServiceInfo>();
        foreach (var service in services.EnumerateArray())
        {
            if (service.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException(
                    "AdGuard Home returned an invalid service in the blocked-services catalog.");
            }

            catalog.Add(new AdGuardServiceInfo(
                ReadRequiredString(service, "id"),
                ReadRequiredString(service, "name")));
        }

        return catalog;
    }

    public async Task<IReadOnlyList<string>> GetUserRulesAsync(
        CancellationToken cancellationToken = default)
    {
        var root = await GetJsonAsync(
            "control/filtering/status",
            "GET /control/filtering/status",
            cancellationToken);
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("user_rules", out var rules)
            || rules.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException(
                "AdGuard Home returned an invalid filtering status: the 'user_rules' list is missing.");
        }

        return ParseStringArray(rules, "user_rules");
    }

    public async Task SetUserRulesAsync(
        IReadOnlyList<string> rules,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rules);

        using var request = await CreateRequestAsync(
            HttpMethod.Post,
            "control/filtering/set_rules",
            cancellationToken);
        request.Content = CreateJsonContent(new SetRulesRequest(rules));
        using var response = await SendAsync(
            request,
            "POST /control/filtering/set_rules",
            cancellationToken);
    }

    public async Task UpdateClientAsync(
        string clientName,
        JsonElement clientData,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientName);
        if (clientData.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("Client data must be a JSON object.", nameof(clientData));
        }

        using var request = await CreateRequestAsync(
            HttpMethod.Post,
            "control/clients/update",
            cancellationToken);
        request.Content = CreateJsonContent(new ClientUpdateRequest(clientName, clientData));
        using var response = await SendAsync(
            request,
            "POST /control/clients/update",
            cancellationToken);
    }

    private async Task<JsonElement> GetJsonAsync(
        string path,
        string operation,
        CancellationToken cancellationToken)
    {
        using var request = await CreateRequestAsync(HttpMethod.Get, path, cancellationToken);
        using var response = await SendAsync(request, operation, cancellationToken);

        try
        {
            var json = await response.Content.ReadFromJsonAsync<JsonElement>(
                cancellationToken: cancellationToken);
            return json.Clone();
        }
        catch (JsonException exception)
        {
            throw new AdGuardIntegrationException(
                $"AdGuard Home returned invalid JSON for {operation}.",
                innerException: exception);
        }
        catch (NotSupportedException exception)
        {
            throw new AdGuardIntegrationException(
                $"AdGuard Home returned an unsupported content type for {operation}.",
                innerException: exception);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        string operation,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return response;
            }

            var statusCode = response.StatusCode;
            response.Dispose();
            throw new AdGuardIntegrationException(
                $"AdGuard Home returned HTTP {(int)statusCode} ({statusCode}) for {operation}.",
                statusCode);
        }
        catch (HttpRequestException exception)
        {
            throw new AdGuardIntegrationException(
                $"Could not connect to AdGuard Home while requesting {operation}.",
                exception.StatusCode,
                exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AdGuardIntegrationException(
                $"The request to AdGuard Home timed out while requesting {operation}.",
                innerException: exception);
        }
    }

    private async Task<HttpRequestMessage> CreateRequestAsync(
        HttpMethod method,
        string path,
        CancellationToken cancellationToken)
    {
        var settings = await settingsProvider.GetConnectionSettingsAsync(cancellationToken);
        if (!Uri.TryCreate(settings.Url, UriKind.Absolute, out var baseAddress)
            || (baseAddress.Scheme != Uri.UriSchemeHttp && baseAddress.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrWhiteSpace(baseAddress.Host)
            || !string.IsNullOrEmpty(baseAddress.UserInfo)
            || !string.IsNullOrEmpty(baseAddress.Query)
            || !string.IsNullOrEmpty(baseAddress.Fragment))
        {
            throw new InvalidOperationException(
                "AdGuard Home URL must be an absolute HTTP or HTTPS URL without embedded credentials, query, or fragment.");
        }

        if (string.IsNullOrWhiteSpace(settings.Username) || string.IsNullOrEmpty(settings.Password))
        {
            throw new InvalidOperationException(
                "AdGuard Home username and password must be configured before making requests.");
        }

        var baseAddressText = baseAddress.AbsoluteUri.EndsWith("/", StringComparison.Ordinal)
            ? baseAddress.AbsoluteUri
            : $"{baseAddress.AbsoluteUri}/";
        var request = new HttpRequestMessage(method, new Uri(new Uri(baseAddressText), path));
        var credentials = Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{settings.Username}:{settings.Password}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        return request;
    }

    private static JsonContent CreateJsonContent<T>(T value)
    {
        var content = JsonContent.Create(value);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return content;
    }

    private static AdGuardClientInfo ParseClient(JsonElement client)
    {
        if (client.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException(
                "AdGuard Home returned an invalid client entry: expected an object.");
        }

        var name = ReadRequiredString(client, "name");
        var identifiers = ReadStringArray(client, "ids", required: true);
        var blockedServices = ReadStringArray(client, "blocked_services");
        bool? useGlobalBlockedServices = null;
        if (client.TryGetProperty("use_global_blocked_services", out var useGlobal))
        {
            if (useGlobal.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                throw new InvalidDataException(
                    $"AdGuard Home returned an invalid 'use_global_blocked_services' value for client '{name}'.");
            }

            useGlobalBlockedServices = useGlobal.GetBoolean();
        }

        JsonElement? blockedServicesSchedule = null;
        if (client.TryGetProperty("blocked_services_schedule", out var schedule)
            && schedule.ValueKind != JsonValueKind.Null)
        {
            if (schedule.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException(
                    $"AdGuard Home returned an invalid 'blocked_services_schedule' value for client '{name}'.");
            }

            blockedServicesSchedule = schedule.Clone();
        }

        return new AdGuardClientInfo(
            name,
            identifiers,
            useGlobalBlockedServices,
            blockedServices,
            blockedServicesSchedule,
            client.Clone());
    }

    private static string ReadRequiredString(JsonElement parent, string propertyName)
    {
        if (!parent.TryGetProperty(propertyName, out var property)
            || property.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(property.GetString()))
        {
            throw new InvalidDataException(
                $"AdGuard Home returned a client without a valid '{propertyName}'.");
        }

        return property.GetString()!;
    }

    private static IReadOnlyList<string> ReadStringArray(
        JsonElement parent,
        string propertyName,
        bool required = false)
    {
        if (!parent.TryGetProperty(propertyName, out var property)
            || property.ValueKind == JsonValueKind.Null)
        {
            if (required)
            {
                throw new InvalidDataException(
                    $"AdGuard Home returned a client without a valid '{propertyName}' list.");
            }

            return [];
        }

        if (property.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException(
                $"AdGuard Home returned an invalid '{propertyName}' list.");
        }

        return ParseStringArray(property, propertyName);
    }

    private static IReadOnlyList<string> ParseStringArray(
        JsonElement list,
        string propertyName)
    {
        var values = new List<string>();
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String
                || item.GetString() is not { } value)
            {
                throw new InvalidDataException(
                    $"AdGuard Home returned a non-string value in '{propertyName}'.");
            }

            values.Add(value);
        }

        return values;
    }

    private sealed record SetRulesRequest(IReadOnlyList<string> Rules);

    private sealed record ClientUpdateRequest(string Name, JsonElement Data);
}
