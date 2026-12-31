using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Net.Http.Json;
using AgFocused.Api.AdGuard;
using AgFocused.Api.Data;
using AgFocused.Api.Data.Entities;
using AgFocused.Api.Profiles;
using AgFocused.Api.Security;
using AgFocused.Api.Sessions;
using AgFocused.Api.Settings;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace AgFocused.Tests;

public sealed class ApiTests
{
    private const string AdminPassword = "Focus-password-2026!";

    [Fact]
    public async Task AdminSetupLoginLogoutAndRateLimitProtectApi()
    {
        using var factory = new ApiTestFactory();
        using var client = CreateHttpsClient(factory);

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/settings")).StatusCode);
        Assert.True(JsonNode.Parse(
            await (await client.GetAsync("/api/auth/status")).Content.ReadAsStringAsync())!
            ["setupRequired"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync(
                "/api/auth/setup",
                new AdminPasswordRequest(AdminPassword))).StatusCode);
        Assert.False(JsonNode.Parse(
            await (await client.GetAsync("/api/auth/status")).Content.ReadAsStringAsync())!
            ["setupRequired"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PostAsJsonAsync(
                "/api/auth/setup",
                new AdminPasswordRequest(AdminPassword))).StatusCode);

        var loginResponse = await client.PostAsJsonAsync(
                "/api/auth/login",
                new AdminPasswordRequest(AdminPassword));
        Assert.Equal(HttpStatusCode.NoContent, loginResponse.StatusCode);
        var authCookie = Assert.Single(loginResponse.Headers.GetValues("Set-Cookie"));
        Assert.Contains("HttpOnly", authCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SameSite=Lax", authCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Secure", authCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsync("/api/auth/logout", content: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/settings")).StatusCode);

        for (var attempt = 0; attempt < 4; attempt++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await client.PostAsJsonAsync(
                    "/api/auth/login",
                    new AdminPasswordRequest("incorrect-password"))).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests,
            (await client.PostAsJsonAsync(
                "/api/auth/login",
                new AdminPasswordRequest("incorrect-password"))).StatusCode);
    }

    [Fact]
    public async Task ProtectedApiListsClientsStartsSessionAndEnforcesStopDelayAndEditLock()
    {
        using var factory = new ApiTestFactory();
        using var client = CreateHttpsClient(factory);
        await SetupAndLoginAsync(client);

        var settings = new SettingsUpdateDto(
            "http://adguard.local:3000",
            "admin",
            "adguard-password",
            30,
            "Czy na pewno?");
        var savedSettings = await client.PutAsJsonAsync("/api/settings", settings);
        Assert.Equal(HttpStatusCode.OK, savedSettings.StatusCode);
        var settingsResponse = await savedSettings.Content.ReadAsStringAsync();
        Assert.DoesNotContain("adguard-password", settingsResponse);
        Assert.Contains("\"adGuardPasswordConfigured\":true", settingsResponse);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsync("/api/adguard/test", content: null)).StatusCode);

        var clientsResponse = await client.GetAsync("/api/clients");
        Assert.Equal(HttpStatusCode.OK, clientsResponse.StatusCode);
        var initialClients = JsonNode.Parse(await clientsResponse.Content.ReadAsStringAsync())!;
        Assert.Equal("Laptop", initialClients["clients"]![0]!["name"]!.GetValue<string>());

        var profile = new ClientProfileUpdateDto("Laptop", ["youtube"], ["focus.example"]);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PutAsJsonAsync("/api/clients/Laptop/profile", profile)).StatusCode);
        var profiledClients = JsonNode.Parse(
            await (await client.GetAsync("/api/clients")).Content.ReadAsStringAsync())!;
        Assert.Equal(
            "youtube",
            profiledClients["clients"]![0]!["profile"]!["services"]![0]!.GetValue<string>());

        var startRequest = new FocusStartRequest(
            25,
            [new FocusClientSelection("Laptop", ["youtube"], ["focus.example"])]);
        var startResponse = await client.PostAsJsonAsync("/api/focus/start", startRequest);
        Assert.Equal(HttpStatusCode.OK, startResponse.StatusCode);
        var started = JsonNode.Parse(await startResponse.Content.ReadAsStringAsync())!;
        Assert.Equal("active", started["session"]!["status"]!.GetValue<string>());
        Assert.Equal("Laptop", started["session"]!["clientNames"]![0]!.GetValue<string>());

        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PutAsJsonAsync("/api/settings", settings)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PutAsJsonAsync("/api/clients/Laptop/profile", profile)).StatusCode);

        var stopRequest = await client.PostAsync("/api/focus/stop-request", content: null);
        Assert.Equal(HttpStatusCode.OK, stopRequest.StatusCode);
        var stopStatus = JsonNode.Parse(await stopRequest.Content.ReadAsStringAsync())!;
        var confirmAvailableAt = DateTimeOffset.Parse(
            stopStatus["session"]!["stopConfirmAvailableAt"]!.GetValue<string>());

        var earlyConfirm = await client.PostAsync("/api/focus/stop-confirm", content: null);
        Assert.Equal(HttpStatusCode.Conflict, earlyConfirm.StatusCode);
        var earlyProblem = JsonNode.Parse(await earlyConfirm.Content.ReadAsStringAsync())!;
        Assert.Equal(
            confirmAvailableAt,
            DateTimeOffset.Parse(earlyProblem["confirmAvailableAt"]!.GetValue<string>()));

        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsync("/api/focus/stop-cancel", content: null)).StatusCode);
        await client.PostAsync("/api/focus/stop-request", content: null);
        factory.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsync("/api/focus/stop-confirm", content: null)).StatusCode);

        var finalStatus = JsonNode.Parse(
            await (await client.GetAsync("/api/status")).Content.ReadAsStringAsync())!;
        Assert.Null(finalStatus["session"]);
        Assert.Equal(
            ["||keep.example^"],
            (await factory.AdGuard.GetUserRulesAsync()).ToArray());
    }

    private static async Task SetupAndLoginAsync(HttpClient client)
    {
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync(
                "/api/auth/setup",
                new AdminPasswordRequest(AdminPassword))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync(
                "/api/auth/login",
                new AdminPasswordRequest(AdminPassword))).StatusCode);
    }

    private static HttpClient CreateHttpsClient(ApiTestFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

    private sealed class ApiTestFactory : WebApplicationFactory<Program>
    {
        private readonly SqliteConnection _connection = new("Data Source=:memory:");

        public ApiTestFactory()
        {
            _connection.Open();
            AdGuard = new FakeApiAdGuardClient();
            Clock = new ManualTimeProvider(
                new DateTimeOffset(2026, 12, 31, 16, 0, 0, TimeSpan.Zero));
        }

        public FakeApiAdGuardClient AdGuard { get; }
        public ManualTimeProvider Clock { get; }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<AgFocusedDbContext>();
                services.RemoveAll<DbContextOptions<AgFocusedDbContext>>();
                services.AddDbContext<AgFocusedDbContext>(options =>
                    options.UseSqlite(_connection));

                services.RemoveAll<IAdGuardClient>();
                services.AddSingleton<IAdGuardClient>(AdGuard);
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(Clock);

                var recoveryWorker = services.SingleOrDefault(descriptor =>
                    descriptor.ServiceType == typeof(IHostedService)
                    && descriptor.ImplementationType == typeof(FocusSessionRecoveryWorker));
                if (recoveryWorker is not null)
                {
                    services.Remove(recoveryWorker);
                }
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                _connection.Dispose();
            }
        }
    }

    private sealed class ManualTimeProvider(DateTimeOffset initialTime) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialTime;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan duration) => _utcNow = _utcNow.Add(duration);
    }

    private sealed class FakeApiAdGuardClient : IAdGuardClient
    {
        private readonly Dictionary<string, AdGuardClientInfo> _clients =
            new(StringComparer.Ordinal)
            {
                ["Laptop"] = CreateClient()
            };
        private IReadOnlyList<string> _rules = ["||keep.example^"];

        public Task TestConnectionAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<IReadOnlyList<AdGuardClientInfo>> GetClientsAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AdGuardClientInfo>>(_clients.Values.ToArray());

        public Task<AdGuardClientInfo?> GetClientAsync(
            string clientName,
            CancellationToken cancellationToken = default)
        {
            _clients.TryGetValue(clientName, out var client);
            return Task.FromResult(client);
        }

        public Task<AdGuardBlockedServicesInfo> GetGlobalBlockedServicesAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new AdGuardBlockedServicesInfo([], null));

        public Task<IReadOnlyList<string>> GetUserRulesAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(_rules);

        public Task UpdateClientAsync(
            string clientName,
            JsonElement clientData,
            CancellationToken cancellationToken = default)
        {
            _clients[clientName] = ParseClient(clientData);
            return Task.CompletedTask;
        }

        public Task SetUserRulesAsync(
            IReadOnlyList<string> rules,
            CancellationToken cancellationToken = default)
        {
            _rules = rules.ToArray();
            return Task.CompletedTask;
        }

        private static AdGuardClientInfo CreateClient()
        {
            using var document = JsonDocument.Parse(
                """
                {
                  "name": "Laptop",
                  "ids": ["192.168.1.11"],
                  "use_global_blocked_services": false,
                  "blocked_services": [],
                  "blocked_services_schedule": null
                }
                """);
            var raw = document.RootElement.Clone();
            return new AdGuardClientInfo(
                "Laptop",
                ["192.168.1.11"],
                false,
                [],
                null,
                raw);
        }

        private static AdGuardClientInfo ParseClient(JsonElement data)
        {
            var name = data.GetProperty("name").GetString()
                ?? throw new InvalidDataException("Client name was missing.");
            var identifiers = data.GetProperty("ids").EnumerateArray()
                .Select(value => value.GetString()
                    ?? throw new InvalidDataException("Client identifier was missing."))
                .ToArray();
            var services = data.GetProperty("blocked_services").EnumerateArray()
                .Select(value => value.GetString()
                    ?? throw new InvalidDataException("Blocked service was missing."))
                .ToArray();
            var schedule = data.GetProperty("blocked_services_schedule");
            return new AdGuardClientInfo(
                name,
                identifiers,
                data.GetProperty("use_global_blocked_services").GetBoolean(),
                services,
                schedule.ValueKind == JsonValueKind.Null ? null : schedule.Clone(),
                data.Clone());
        }
    }
}
