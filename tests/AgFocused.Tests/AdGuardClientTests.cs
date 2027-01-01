using System.Net;
using System.Text.Json;
using AgFocused.Api.AdGuard;
using AgFocused.Api.Settings;

namespace AgFocused.Tests;

public sealed class AdGuardClientTests
{
    [Fact]
    public async Task GetClientsAsync_ReturnsPersistentClientsAndUsesBasicAuthentication()
    {
        using var handler = new StubHandler(request =>
        {
            Assert.Equal(
                new Uri("http://adguard.local:3000/control/clients"),
                request.RequestUri);
            Assert.Equal(
                "Basic " + Convert.ToBase64String("admin:secret"u8),
                request.Headers.Authorization?.ToString());

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """
                    {
                      "clients": [
                        {
                          "name": "Telefon",
                          "ids": ["192.168.1.20", "phone.local"],
                          "use_global_blocked_services": false,
                          "blocked_services": ["youtube"],
                          "blocked_services_schedule": {
                            "time_zone": "Local",
                            "mon": { "start": 0, "end": 3600000 }
                          }
                        }
                      ],
                      "auto_clients": [
                        { "ip": "192.168.1.21", "name": "Auto" }
                      ]
                    }
                    """)
            };
        });
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient);

        var clients = await client.GetClientsAsync();

        var result = Assert.Single(clients);
        Assert.Equal("Telefon", result.Name);
        Assert.Equal(["192.168.1.20", "phone.local"], result.Identifiers);
        Assert.False(result.UseGlobalBlockedServices);
        Assert.Equal(["youtube"], result.BlockedServices);
        Assert.Equal("Local", result.BlockedServicesSchedule!.Value.GetProperty("time_zone").GetString());
        Assert.Equal("Telefon", result.RawData.GetProperty("name").GetString());
    }

    [Fact]
    public async Task GetClientAsync_MatchesPersistentClientNameExactly()
    {
        using var handler = JsonHandler(
            "http://adguard.local:3000/control/clients",
            """
            {
              "clients": [
                { "name": "Telefon", "ids": ["192.168.1.20"] },
                { "name": "telefon", "ids": ["192.168.1.21"] }
              ],
              "auto_clients": []
            }
            """);
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient);

        var result = await client.GetClientAsync("Telefon");

        Assert.Equal("Telefon", result?.Name);
        Assert.Equal(["192.168.1.20"], result?.Identifiers);
    }

    [Fact]
    public async Task GetUserRulesAsync_ReturnsTheCompleteUserRulesList()
    {
        using var handler = JsonHandler(
            "http://adguard.local:3000/control/filtering/status",
            """
            {
              "enabled": true,
              "user_rules": ["||example.org^", "! keep this comment"]
            }
            """);
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient);

        var rules = await client.GetUserRulesAsync();

        Assert.Equal(["||example.org^", "! keep this comment"], rules);
    }

    [Fact]
    public async Task GetGlobalBlockedServicesAsyncReadsIdsAndSchedule()
    {
        using var handler = JsonHandler(
            "http://adguard.local:3000/control/blocked_services/get",
            """
            {
              "ids": ["youtube", "instagram"],
              "schedule": { "time_zone": "Local" }
            }
            """);
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient);

        var settings = await client.GetGlobalBlockedServicesAsync();

        Assert.Equal(["youtube", "instagram"], settings.Ids);
        Assert.Equal("Local", settings.Schedule!.Value.GetProperty("time_zone").GetString());
    }

    [Fact]
    public async Task GetBlockedServicesCatalogAsyncReadsServiceIdsAndNames()
    {
        using var handler = JsonHandler(
            "http://adguard.local:3000/control/blocked_services/all",
            """
            {
              "blocked_services": [
                { "id": "youtube", "name": "YouTube", "rules": ["||youtube.com^"] },
                { "id": "instagram", "name": "Instagram", "rules": ["||instagram.com^"] }
              ],
              "groups": []
            }
            """);
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient);

        var services = await client.GetBlockedServicesCatalogAsync();

        Assert.Equal(
            [
                new AdGuardServiceInfo("youtube", "YouTube"),
                new AdGuardServiceInfo("instagram", "Instagram")
            ],
            services);
    }

    [Fact]
    public async Task SetUserRulesAsync_PostsTheEntireRulesList()
    {
        using var handler = new StubHandler(request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(
                new Uri("http://adguard.local:3000/control/filtering/set_rules"),
                request.RequestUri);
            Assert.Equal("application/json", request.Content?.Headers.ContentType?.ToString());
            using var body = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            Assert.Equal(
                ["||example.org^", "! ag-focused start", "! ag-focused end"],
                body.RootElement.GetProperty("rules").EnumerateArray()
                    .Select(rule => rule.GetString()
                        ?? throw new InvalidDataException("Expected rule text in request body."))
                    .ToArray());

            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient);

        await client.SetUserRulesAsync(
            ["||example.org^", "! ag-focused start", "! ag-focused end"]);
    }

    [Fact]
    public async Task UpdateClientAsyncPostsTheWholeClientRecord()
    {
        using var handler = new StubHandler(request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(
                new Uri("http://adguard.local:3000/control/clients/update"),
                request.RequestUri);
            Assert.Equal("application/json", request.Content?.Headers.ContentType?.ToString());
            using var body = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            Assert.Equal("Laptop", body.RootElement.GetProperty("name").GetString());
            var data = body.RootElement.GetProperty("data");
            Assert.False(data.GetProperty("use_global_blocked_services").GetBoolean());
            Assert.Equal("youtube", data.GetProperty("blocked_services")[0].GetString());
            Assert.Equal(JsonValueKind.Null, data.GetProperty("blocked_services_schedule").ValueKind);

            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient);
        using var dataDocument = JsonDocument.Parse(
            """
            {
              "name": "Laptop",
              "ids": ["192.168.1.11"],
              "use_global_blocked_services": false,
              "blocked_services": ["youtube"],
              "blocked_services_schedule": null
            }
            """);

        await client.UpdateClientAsync("Laptop", dataDocument.RootElement);
    }

    [Fact]
    public async Task TestConnectionAsync_ReportsHttpErrorsWithStatusCode()
    {
        using var handler = new StubHandler(request =>
        {
            Assert.Equal(
                new Uri("http://adguard.local:3000/control/status"),
                request.RequestUri);
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        });
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient);

        var exception = await Assert.ThrowsAsync<AdGuardIntegrationException>(
            () => client.TestConnectionAsync());

        Assert.Equal(HttpStatusCode.Unauthorized, exception.StatusCode);
        Assert.Contains("HTTP 401", exception.Message);
    }

    [Fact]
    public async Task TestConnectionAsync_ReportsNetworkErrorsClearly()
    {
        using var handler = new StubHandler(_ =>
            throw new HttpRequestException("Connection refused."));
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient);

        var exception = await Assert.ThrowsAsync<AdGuardIntegrationException>(
            () => client.TestConnectionAsync());

        Assert.Contains("Could not connect to AdGuard Home", exception.Message);
        Assert.IsType<HttpRequestException>(exception.InnerException);
    }

    [Fact]
    public async Task GetClientsAsync_WithoutCredentialsThrowsConfigurationError()
    {
        using var handler = new StubHandler(_ =>
            throw new InvalidOperationException("The handler should not be called."));
        using var httpClient = new HttpClient(handler);
        var client = new AdGuardClient(
            httpClient,
            new StubSettingsProvider(new AdGuardConnectionSettings(
                "http://adguard.local:3000",
                null,
                null)));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.GetClientsAsync());

        Assert.Contains("username and password", exception.Message);
    }

    private static AdGuardClient CreateClient(HttpClient httpClient) =>
        new(
            httpClient,
            new StubSettingsProvider(new AdGuardConnectionSettings(
                "http://adguard.local:3000",
                "admin",
                "secret")));

    private static StubHandler JsonHandler(string expectedUri, string json) =>
        new(request =>
        {
            Assert.Equal(new Uri(expectedUri), request.RequestUri);
            Assert.Equal(HttpMethod.Get, request.Method);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
            };
        });

    private sealed class StubHandler(
        Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(responseFactory(request));
    }

    private sealed class StubSettingsProvider(
        AdGuardConnectionSettings settings) : IAdGuardSettingsProvider
    {
        public Task<AdGuardConnectionSettings> GetConnectionSettingsAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(settings);
    }
}
