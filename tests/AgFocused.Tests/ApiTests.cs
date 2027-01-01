using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Net.Http.Json;
using AgFocused.Api.AdGuard;
using AgFocused.Api.Contracts;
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
        Assert.False(profiledClients["clients"]![0]!["profile"]!["youtubeNoFeed"]!.GetValue<bool>());

        var catalogResponse = await client.GetAsync("/api/services");
        Assert.Equal(HttpStatusCode.OK, catalogResponse.StatusCode);
        var catalog = JsonNode.Parse(await catalogResponse.Content.ReadAsStringAsync())!;
        Assert.Equal("youtube", catalog[0]!["id"]!.GetValue<string>());
        Assert.Equal("YouTube", catalog[0]!["name"]!.GetValue<string>());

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

    [Fact]
    public async Task ExtensionTokenIsScopedToClientAndCanBeRotatedOrRevoked()
    {
        using var factory = new ApiTestFactory();
        using var adminClient = CreateHttpsClient(factory);
        await SetupAndLoginAsync(adminClient);
        Assert.Equal(HttpStatusCode.OK,
            (await adminClient.PutAsJsonAsync(
                "/api/clients/Laptop/profile",
                new ClientProfileUpdateDto("Laptop", [], [], YoutubeNoFeed: true))).StatusCode);
        var noTokenInfo = JsonNode.Parse(
            await (await adminClient.GetAsync("/api/extension/token/Laptop"))
                .Content.ReadAsStringAsync())!;
        Assert.False(noTokenInfo["configured"]!.GetValue<bool>());

        var createdResponse = await adminClient.PostAsJsonAsync(
            "/api/extension/token",
            new ExtensionTokenRequest("Laptop"));
        Assert.Equal(HttpStatusCode.OK, createdResponse.StatusCode);
        var created = JsonNode.Parse(await createdResponse.Content.ReadAsStringAsync())!;
        var firstToken = created["token"]!.GetValue<string>();
        Assert.Equal("Laptop", created["clientName"]!.GetValue<string>());
        var tabletTokenResponse = await adminClient.PostAsJsonAsync(
            "/api/extension/token",
            new ExtensionTokenRequest("Tablet"));
        var tabletToken = JsonNode.Parse(await tabletTokenResponse.Content.ReadAsStringAsync())!
            ["token"]!.GetValue<string>();
        var tokenInfo = JsonNode.Parse(
            await (await adminClient.GetAsync("/api/extension/token/Laptop"))
                .Content.ReadAsStringAsync())!;
        Assert.True(tokenInfo["configured"]!.GetValue<bool>());
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AgFocusedDbContext>();
            var persistedHash = (await dbContext.ExtensionClientTokens
                .SingleAsync(item => item.ClientName == "Laptop")).TokenHash;
            Assert.NotEqual(firstToken, persistedHash);
            Assert.Equal(64, persistedHash.Length);
        }

        using var extensionClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        extensionClient.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", firstToken);
        var inactive = JsonNode.Parse(
            await (await extensionClient.GetAsync("/api/extension/status"))
                .Content.ReadAsStringAsync())!;
        Assert.False(inactive["active"]!.GetValue<bool>());

        var startResponse = await adminClient.PostAsJsonAsync(
            "/api/focus/start",
            new FocusStartRequest(
                25,
                [new FocusClientSelection("Laptop", [], [], YoutubeNoFeed: true)]));
        Assert.Equal(HttpStatusCode.OK, startResponse.StatusCode);
        var active = JsonNode.Parse(
            await (await extensionClient.GetAsync("/api/extension/status"))
                .Content.ReadAsStringAsync())!;
        Assert.True(active["active"]!.GetValue<bool>());
        Assert.True(active["youtubeNoFeed"]!.GetValue<bool>());
        Assert.NotNull(active["endsAt"]);
        using var tabletExtensionClient = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });
        tabletExtensionClient.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", tabletToken);
        var tabletStatus = JsonNode.Parse(
            await (await tabletExtensionClient.GetAsync("/api/extension/status"))
                .Content.ReadAsStringAsync())!;
        Assert.False(tabletStatus["active"]!.GetValue<bool>());

        var rotatedResponse = await adminClient.PostAsJsonAsync(
            "/api/extension/token",
            new ExtensionTokenRequest("Laptop"));
        var rotated = JsonNode.Parse(await rotatedResponse.Content.ReadAsStringAsync())!;
        var secondToken = rotated["token"]!.GetValue<string>();
        Assert.NotEqual(firstToken, secondToken);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await extensionClient.GetAsync("/api/extension/status")).StatusCode);

        extensionClient.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", secondToken);
        Assert.Equal(HttpStatusCode.OK,
            (await extensionClient.GetAsync("/api/extension/status")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await adminClient.DeleteAsync("/api/extension/token/Laptop")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await extensionClient.GetAsync("/api/extension/status")).StatusCode);
        var revokedInfo = JsonNode.Parse(
            await (await adminClient.GetAsync("/api/extension/token/Laptop"))
                .Content.ReadAsStringAsync())!;
        Assert.False(revokedInfo["configured"]!.GetValue<bool>());
    }

    [Fact]
    public async Task ProfileAndFocusApiRejectConflictingYoutubeModes()
    {
        using var factory = new ApiTestFactory();
        using var client = CreateHttpsClient(factory);
        await SetupAndLoginAsync(client);

        var profileConflict = await client.PutAsJsonAsync(
            "/api/clients/Laptop/profile",
            new ClientProfileUpdateDto(
                "Laptop",
                ["youtube"],
                [],
                YoutubeNoFeed: true));
        Assert.Equal(HttpStatusCode.BadRequest, profileConflict.StatusCode);

        Assert.Equal(HttpStatusCode.OK,
            (await client.PutAsJsonAsync(
                "/api/clients/Laptop/profile",
                new ClientProfileUpdateDto("Laptop", [], [], YoutubeNoFeed: true))).StatusCode);
        var sessionConflict = await client.PostAsJsonAsync(
            "/api/focus/start",
            new FocusStartRequest(
                25,
                [new FocusClientSelection("Laptop", ["youtube"], [], YoutubeNoFeed: false)]));
        Assert.Equal(HttpStatusCode.BadRequest, sessionConflict.StatusCode);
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
            Clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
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
                ["Laptop"] = CreateClient("Laptop", "192.168.1.11"),
                ["Tablet"] = CreateClient("Tablet", "192.168.1.12")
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

        public Task<IReadOnlyList<AdGuardServiceInfo>> GetBlockedServicesCatalogAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AdGuardServiceInfo>>(
                [new AdGuardServiceInfo("youtube", "YouTube")]);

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

        private static AdGuardClientInfo CreateClient(string name, string address)
        {
            using var document = JsonDocument.Parse(JsonSerializer.Serialize(new
            {
                name,
                ids = new[] { address },
                use_global_blocked_services = false,
                blocked_services = Array.Empty<string>(),
                blocked_services_schedule = (object?)null
            }));
            var raw = document.RootElement.Clone();
            return new AdGuardClientInfo(
                name,
                [address],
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
