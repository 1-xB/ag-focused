using System.Text.Json;
using System.Text.Json.Nodes;
using AgFocused.Api.AdGuard;
using AgFocused.Api.Data;
using AgFocused.Api.Sessions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AgFocused.Tests;

public sealed class FocusMutationTests
{
    [Fact]
    public async Task PlannerCombinesGlobalAndSessionServicesWithoutWriting()
    {
        await using var database = await TestDatabase.CreateAsync();
        var clientName = "Desk, O'Neil|\\Mac";
        var adGuard = new FakeAdGuardClient(
            [
                CreateClient(
                    clientName,
                    ["192.168.1.10"],
                    useGlobal: true,
                    blockedServices: ["legacy"],
                    schedule: new { time_zone = "Local" })
            ],
            ["! preserve this rule"]);
        adGuard.GlobalServices = ["youtube", "instagram"];
        var planner = new FocusMutationPlanner(adGuard);

        var plan = await planner.CreatePlanAsync(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddMinutes(25),
            [new FocusClientSelection(clientName, ["youtube", "reddit"], ["example.org"])]);

        var clientPlan = Assert.Single(plan.Clients);
        Assert.False(clientPlan.PlannedData.GetProperty("use_global_blocked_services").GetBoolean());
        Assert.Equal(["youtube", "instagram", "reddit"], clientPlan.PlannedBlockedServices);
        Assert.Null(clientPlan.PlannedData.GetProperty("blocked_services_schedule").GetString());
        Assert.Equal(
            """||example.org^$client='Desk\, O\'Neil\|\\Mac'""",
            Assert.Single(plan.GeneratedDomainRules));
        Assert.Equal(["! preserve this rule"], plan.OriginalUserRules);
        Assert.Equal(["! preserve this rule", SessionRuleBlock.StartMarker,
            plan.GeneratedDomainRules[0], SessionRuleBlock.EndMarker], plan.PlannedUserRules);
        Assert.Equal(0, adGuard.ClientUpdateCount);
        Assert.Equal(0, adGuard.UserRuleWriteCount);
    }

    [Fact]
    public void DomainRuleBuilderRejectsInvalidDomainAndControlCharacters()
    {
        Assert.Throws<ArgumentException>(() =>
            DomainRuleBuilder.Build("Laptop", "https://example.org/path"));
        Assert.Throws<ArgumentException>(() =>
            DomainRuleBuilder.Build("Laptop\n! ||evil.test^", "example.org"));
    }

    [Fact]
    public async Task ApplyPersistsSnapshotAndExactAppliedChanges()
    {
        await using var database = await TestDatabase.CreateAsync();
        var adGuard = new FakeAdGuardClient(
            [CreateClient("Laptop", ["192.168.1.11"], false, ["existing"])],
            ["||keep.example^"]);
        var planner = new FocusMutationPlanner(adGuard);
        var plan = await CreatePlanAsync(planner, "Laptop", ["youtube"], ["focus.example"]);
        var service = new FocusSessionMutationService(database.Context, adGuard);

        await service.ApplyAsync(plan);
        var session = await database.Context.Sessions.SingleAsync();
        var applied = JsonSerializer.Deserialize<AppliedMutationState>(session.AppliedChangesJson)!;
        var updatedClient = Assert.Single(await adGuard.GetClientsAsync());

        Assert.Equal("active", session.Status);
        Assert.Equal(["existing", "youtube"], updatedClient.BlockedServices);
        Assert.False(updatedClient.UseGlobalBlockedServices);
        Assert.Equal(
            [
                "||keep.example^",
                SessionRuleBlock.StartMarker,
                "||focus.example^$client='Laptop'",
                SessionRuleBlock.EndMarker
            ],
            await adGuard.GetUserRulesAsync());
        Assert.Single(applied.Clients);
        Assert.True(applied.Clients[0].ApplyConfirmed);
        Assert.True(applied.UserRulesApplied);
        Assert.Contains("Laptop", session.ClientNamesJson);
        Assert.Contains("existing", session.SnapshotsJson);
    }

    [Fact]
    public async Task RestoreRemovesOnlySessionChangesAndPreservesManualEdits()
    {
        await using var database = await TestDatabase.CreateAsync();
        var adGuard = new FakeAdGuardClient(
            [CreateClient(
                "Laptop",
                ["192.168.1.11"],
                false,
                ["existing"],
                schedule: new { time_zone = "Local", mon = new { start = 0, end = 60000 } })],
            ["||keep.example^"]);
        var planner = new FocusMutationPlanner(adGuard);
        var plan = await CreatePlanAsync(planner, "Laptop", ["youtube"], ["focus.example"]);
        var service = new FocusSessionMutationService(database.Context, adGuard);
        await service.ApplyAsync(plan);

        adGuard.SetClientData(CreateClient(
            "Laptop",
            ["192.168.1.11"],
            false,
            ["existing", "youtube", "manual"],
            schedule: new { time_zone = "Europe/Warsaw", mon = new { start = 0, end = 120000 } },
            tags: ["manual-tag"]));
        adGuard.SetRules(
            ["||keep.example^", SessionRuleBlock.StartMarker, "||manual-inside.example^",
                SessionRuleBlock.EndMarker, "||manual-outside.example^"]);

        await service.RestoreAsync(plan.SessionId);

        var restoredClient = Assert.Single(await adGuard.GetClientsAsync());
        var session = await database.Context.Sessions.SingleAsync();
        Assert.Equal(["existing", "manual"], restoredClient.BlockedServices);
        Assert.Equal("Europe/Warsaw", restoredClient.BlockedServicesSchedule!.Value
            .GetProperty("time_zone").GetString());
        Assert.Equal(["manual-tag"], restoredClient.RawData.GetProperty("tags")
            .EnumerateArray()
            .Select(value => value.GetString()
                ?? throw new InvalidDataException("Expected a client tag."))
            .ToArray());
        Assert.Equal(
            ["||keep.example^", "||manual-outside.example^"],
            await adGuard.GetUserRulesAsync());
        Assert.Equal("completed", session.Status);
    }

    [Fact]
    public async Task RestoreGlobalClientReturnsToGlobalModeAndOriginalSchedule()
    {
        await using var database = await TestDatabase.CreateAsync();
        var adGuard = new FakeAdGuardClient(
            [CreateClient(
                "Laptop",
                ["192.168.1.11"],
                true,
                ["legacy"],
                schedule: new { time_zone = "Local", mon = new { start = 0, end = 60000 } })],
            []);
        adGuard.GlobalServices = ["youtube"];
        var planner = new FocusMutationPlanner(adGuard);
        var plan = await CreatePlanAsync(planner, "Laptop", ["reddit"], []);
        var service = new FocusSessionMutationService(database.Context, adGuard);
        await service.ApplyAsync(plan);

        var duringSession = (await adGuard.GetClientsAsync()).Single();
        Assert.False(duringSession.UseGlobalBlockedServices);
        Assert.Equal(["youtube", "reddit"], duringSession.BlockedServices);
        Assert.Equal(JsonValueKind.Null,
            duringSession.RawData.GetProperty("blocked_services_schedule").ValueKind);

        await service.RestoreAsync(plan.SessionId);

        var restored = (await adGuard.GetClientsAsync()).Single();
        Assert.True(restored.UseGlobalBlockedServices);
        Assert.Equal(["legacy"], restored.BlockedServices);
        Assert.Equal("Local", restored.BlockedServicesSchedule!.Value
            .GetProperty("time_zone").GetString());
    }

    [Fact]
    public async Task PartialApplyFailureRollsBackAlreadyAppliedClients()
    {
        await using var database = await TestDatabase.CreateAsync();
        var adGuard = new FakeAdGuardClient(
            [
                CreateClient("First", ["192.168.1.11"], false, ["existing"]),
                CreateClient("Second", ["192.168.1.12"], false, ["existing"])
            ],
            []);
        adGuard.FailNextUpdateForClient = "Second";
        var planner = new FocusMutationPlanner(adGuard);
        var plan = await planner.CreatePlanAsync(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddMinutes(25),
            [
                new FocusClientSelection("First", ["youtube"], []),
                new FocusClientSelection("Second", ["youtube"], [])
            ]);
        var service = new FocusSessionMutationService(database.Context, adGuard);

        await Assert.ThrowsAsync<AdGuardIntegrationException>(() => service.ApplyAsync(plan));

        var clients = await adGuard.GetClientsAsync();
        Assert.All(clients, client => Assert.Equal(["existing"], client.BlockedServices));
        Assert.Equal("failed", (await database.Context.Sessions.SingleAsync()).Status);
    }

    [Fact]
    public async Task FailedRuleWriteRollsBackClientAndRemovesPossiblyAppliedRuleBlock()
    {
        await using var database = await TestDatabase.CreateAsync();
        var adGuard = new FakeAdGuardClient(
            [CreateClient("Laptop", ["192.168.1.11"], false, ["existing"])],
            ["||keep.example^"]);
        adGuard.FailNextRuleWriteAfterApplying = true;
        var planner = new FocusMutationPlanner(adGuard);
        var plan = await CreatePlanAsync(planner, "Laptop", ["youtube"], ["focus.example"]);
        var service = new FocusSessionMutationService(database.Context, adGuard);

        await Assert.ThrowsAsync<AdGuardIntegrationException>(() => service.ApplyAsync(plan));

        Assert.Equal(["existing"], (await adGuard.GetClientsAsync()).Single().BlockedServices);
        Assert.Equal(["||keep.example^"], await adGuard.GetUserRulesAsync());
        Assert.Equal("failed", (await database.Context.Sessions.SingleAsync()).Status);
    }

    [Fact]
    public async Task FailedRestoreRemainsRetryableAndDoesNotMarkSessionComplete()
    {
        await using var database = await TestDatabase.CreateAsync();
        var adGuard = new FakeAdGuardClient(
            [CreateClient("Laptop", ["192.168.1.11"], false, ["existing"])],
            []);
        var planner = new FocusMutationPlanner(adGuard);
        var plan = await CreatePlanAsync(planner, "Laptop", ["youtube"], []);
        var service = new FocusSessionMutationService(database.Context, adGuard);
        await service.ApplyAsync(plan);
        adGuard.FailNextUpdateForClient = "Laptop";

        await Assert.ThrowsAsync<AdGuardIntegrationException>(
            () => service.RestoreAsync(plan.SessionId));

        Assert.Equal("restoring", (await database.Context.Sessions.SingleAsync()).Status);
        await service.RestoreAsync(plan.SessionId);

        Assert.Equal("completed", (await database.Context.Sessions.SingleAsync()).Status);
        Assert.Equal(["existing"], (await adGuard.GetClientsAsync()).Single().BlockedServices);
    }

    [Fact]
    public async Task LifecycleValidatesDurationAndAllowsOnlyOneActiveSession()
    {
        await using var database = await TestDatabase.CreateAsync();
        var adGuard = new FakeAdGuardClient(
            [CreateClient("Laptop", ["192.168.1.11"], false, [])],
            []);
        var clock = new ManualTimeProvider(
            new DateTimeOffset(2026, 12, 31, 16, 0, 0, TimeSpan.Zero));
        var mutationService = new FocusSessionMutationService(database.Context, adGuard);
        var lifecycle = new FocusSessionLifecycleService(
            database.Context,
            new FocusMutationPlanner(adGuard),
            mutationService,
            new FocusSessionOperationGate(),
            clock);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            lifecycle.StartAsync(
                TimeSpan.Zero,
                [new FocusClientSelection("Laptop", ["youtube"], [])]));
        var plan = await lifecycle.StartAsync(
            TimeSpan.FromMinutes(25),
            [new FocusClientSelection("Laptop", ["youtube"], [])]);

        Assert.Equal(clock.GetUtcNow(), plan.StartedAt);
        Assert.Equal(clock.GetUtcNow().AddMinutes(25), plan.EndsAt);
        Assert.Equal("active", (await database.Context.Sessions.SingleAsync()).Status);
        await using (var concurrentContext = database.CreateContext())
        {
            concurrentContext.Sessions.Add(new AgFocused.Api.Data.Entities.FocusSession
            {
                Id = Guid.NewGuid(),
                StartedAt = clock.GetUtcNow(),
                EndsAt = clock.GetUtcNow().AddMinutes(25),
                ActiveSlot = 1
            });
            await Assert.ThrowsAsync<DbUpdateException>(
                () => concurrentContext.SaveChangesAsync());
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            lifecycle.StartAsync(
                TimeSpan.FromMinutes(25),
                [new FocusClientSelection("Laptop", ["reddit"], [])]));
        Assert.Single(await database.Context.Sessions.ToArrayAsync());
    }

    [Fact]
    public void SessionStateMachineRejectsIllegalTransitionsAndReleasesActiveSlotAtCompletion()
    {
        var session = new AgFocused.Api.Data.Entities.FocusSession
        {
            Status = "active",
            ActiveSlot = 1
        };

        FocusSessionStatusTransitions.Transition(
            session,
            AgFocused.Api.Contracts.FocusSessionState.Restoring);
        Assert.Equal("restoring", session.Status);
        Assert.Equal(1, session.ActiveSlot);

        FocusSessionStatusTransitions.Transition(
            session,
            AgFocused.Api.Contracts.FocusSessionState.Completed);
        Assert.Equal("completed", session.Status);
        Assert.Null(session.ActiveSlot);
        Assert.Throws<InvalidOperationException>(() =>
            FocusSessionStatusTransitions.Transition(
                session,
                AgFocused.Api.Contracts.FocusSessionState.Active));
    }

    [Fact]
    public async Task RecoveryKeepsFutureSessionAndRestoresItAfterItsEndTime()
    {
        await using var database = await TestDatabase.CreateAsync();
        var adGuard = new FakeAdGuardClient(
            [CreateClient("Laptop", ["192.168.1.11"], false, ["existing"])],
            []);
        var clock = new ManualTimeProvider(
            new DateTimeOffset(2026, 12, 31, 16, 0, 0, TimeSpan.Zero));
        var lifecycle = new FocusSessionLifecycleService(
            database.Context,
            new FocusMutationPlanner(adGuard),
            new FocusSessionMutationService(database.Context, adGuard),
            new FocusSessionOperationGate(),
            clock);
        var plan = await lifecycle.StartAsync(
            TimeSpan.FromMinutes(25),
            [new FocusClientSelection("Laptop", ["youtube"], [])]);

        await using (var restartedContext = database.CreateContext())
        {
            var recovery = new FocusSessionRecoveryService(
                restartedContext,
                new FocusSessionMutationService(restartedContext, adGuard),
                new FocusSessionOperationGate(),
                clock);

            Assert.Equal(0, await recovery.RecoverAsync());
            Assert.Equal("active", (await restartedContext.Sessions.SingleAsync()).Status);

            clock.Advance(TimeSpan.FromMinutes(25));
            Assert.Equal(1, await recovery.RecoverAsync());
            var recoveredSession = await restartedContext.Sessions.SingleAsync();
            Assert.Equal("completed", recoveredSession.Status);
            Assert.Equal("timer", recoveredSession.EndReason);
        }

        Assert.Equal(
            ["existing"],
            (await adGuard.GetClientsAsync()).Single().BlockedServices);
    }

    [Fact]
    public async Task RecoveryRollsBackStartingSessionAfterRestart()
    {
        await using var database = await TestDatabase.CreateAsync();
        var adGuard = new FakeAdGuardClient(
            [CreateClient("Laptop", ["192.168.1.11"], false, ["existing"])],
            []);
        var clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var lifecycle = new FocusSessionLifecycleService(
            database.Context,
            new FocusMutationPlanner(adGuard),
            new FocusSessionMutationService(database.Context, adGuard),
            new FocusSessionOperationGate(),
            clock);
        await lifecycle.StartAsync(
            TimeSpan.FromMinutes(25),
            [new FocusClientSelection("Laptop", ["youtube"], [])]);
        var interruptedSession = await database.Context.Sessions.SingleAsync();
        interruptedSession.Status = "starting";
        await database.Context.SaveChangesAsync();

        await using var restartedContext = database.CreateContext();
        var recovery = new FocusSessionRecoveryService(
            restartedContext,
            new FocusSessionMutationService(restartedContext, adGuard),
            new FocusSessionOperationGate(),
            clock);

        Assert.Equal(1, await recovery.RecoverAsync());
        Assert.Equal("failed", (await restartedContext.Sessions.SingleAsync()).Status);
        Assert.Equal(
            ["existing"],
            (await adGuard.GetClientsAsync()).Single().BlockedServices);
    }

    [Fact]
    public async Task RecoveryRetriesRestoringSessionAfterRestartWhenAdGuardWasUnavailable()
    {
        await using var database = await TestDatabase.CreateAsync();
        var adGuard = new FakeAdGuardClient(
            [CreateClient("Laptop", ["192.168.1.11"], false, ["existing"])],
            []);
        var clock = new ManualTimeProvider(
            new DateTimeOffset(2026, 12, 31, 16, 0, 0, TimeSpan.Zero));
        var lifecycle = new FocusSessionLifecycleService(
            database.Context,
            new FocusMutationPlanner(adGuard),
            new FocusSessionMutationService(database.Context, adGuard),
            new FocusSessionOperationGate(),
            clock);
        await lifecycle.StartAsync(
            TimeSpan.FromMinutes(25),
            [new FocusClientSelection("Laptop", ["youtube"], [])]);
        clock.Advance(TimeSpan.FromMinutes(25));
        adGuard.FailNextUpdateForClient = "Laptop";

        var firstRecovery = new FocusSessionRecoveryService(
            database.Context,
            new FocusSessionMutationService(database.Context, adGuard),
            new FocusSessionOperationGate(),
            clock);
        await Assert.ThrowsAsync<AdGuardIntegrationException>(() => firstRecovery.RecoverAsync());
        var restoringSession = await database.Context.Sessions.SingleAsync();
        Assert.Equal("restoring", restoringSession.Status);
        Assert.Equal("timer", restoringSession.EndReason);

        await using var restartedContext = database.CreateContext();
        var restartedRecovery = new FocusSessionRecoveryService(
            restartedContext,
            new FocusSessionMutationService(restartedContext, adGuard),
            new FocusSessionOperationGate(),
            clock);

        Assert.Equal(1, await restartedRecovery.RecoverAsync());
        Assert.Equal("completed", (await restartedContext.Sessions.SingleAsync()).Status);
        Assert.Equal(
            ["existing"],
            (await adGuard.GetClientsAsync()).Single().BlockedServices);
    }

    private static async Task<FocusMutationPlan> CreatePlanAsync(
        FocusMutationPlanner planner,
        string clientName,
        IReadOnlyList<string> services,
        IReadOnlyList<string> domains) =>
        await planner.CreatePlanAsync(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddMinutes(25),
            [new FocusClientSelection(clientName, services, domains)]);

    private static AdGuardClientInfo CreateClient(
        string name,
        IReadOnlyList<string> identifiers,
        bool useGlobal,
        IReadOnlyList<string> blockedServices,
        object? schedule = null,
        IReadOnlyList<string>? tags = null)
    {
        var data = new JsonObject
        {
            ["name"] = name,
            ["ids"] = JsonSerializer.SerializeToNode(identifiers),
            ["use_global_blocked_services"] = useGlobal,
            ["blocked_services"] = JsonSerializer.SerializeToNode(blockedServices),
            ["blocked_services_schedule"] = schedule is null
                ? null
                : JsonSerializer.SerializeToNode(schedule),
            ["tags"] = JsonSerializer.SerializeToNode(tags ?? [])
        };
        using var document = JsonDocument.Parse(data.ToJsonString());
        var rawData = document.RootElement.Clone();
        JsonElement? scheduleData = rawData.GetProperty("blocked_services_schedule").ValueKind
            == JsonValueKind.Null
                ? null
                : rawData.GetProperty("blocked_services_schedule").Clone();
        return new AdGuardClientInfo(
            name,
            identifiers,
            useGlobal,
            blockedServices,
            scheduleData,
            rawData);
    }

    private sealed class TestDatabase : IAsyncDisposable
    {
        private TestDatabase(SqliteConnection connection, AgFocusedDbContext context)
        {
            Connection = connection;
            Context = context;
        }

        public SqliteConnection Connection { get; }
        public AgFocusedDbContext Context { get; }

        public static async Task<TestDatabase> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var database = new TestDatabase(connection, CreateContext(connection));
            var context = database.Context;
            await context.Database.MigrateAsync();
            return database;
        }

        public AgFocusedDbContext CreateContext() => CreateContext(Connection);

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await Connection.DisposeAsync();
        }

        private static AgFocusedDbContext CreateContext(SqliteConnection connection)
        {
            var options = new DbContextOptionsBuilder<AgFocusedDbContext>()
                .UseSqlite(connection)
                .Options;
            return new AgFocusedDbContext(options);
        }
    }

    private sealed class ManualTimeProvider(DateTimeOffset initialTime) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialTime;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan duration) => _utcNow = _utcNow.Add(duration);
    }

    private sealed class FakeAdGuardClient(
        IEnumerable<AdGuardClientInfo> clients,
        IReadOnlyList<string> rules) : IAdGuardClient
    {
        private readonly Dictionary<string, AdGuardClientInfo> _clients =
            clients.ToDictionary(client => client.Name, StringComparer.Ordinal);
        private IReadOnlyList<string> _rules = rules.ToArray();

        public IReadOnlyList<string> GlobalServices { get; set; } = [];
        public string? FailNextUpdateForClient { get; set; }
        public bool FailNextRuleWriteAfterApplying { get; set; }
        public int ClientUpdateCount { get; private set; }
        public int UserRuleWriteCount { get; private set; }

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
            Task.FromResult(new AdGuardBlockedServicesInfo(GlobalServices, null));

        public Task<IReadOnlyList<AdGuardServiceInfo>> GetBlockedServicesCatalogAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AdGuardServiceInfo>>([]);

        public Task<IReadOnlyList<string>> GetUserRulesAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(_rules);

        public Task UpdateClientAsync(
            string clientName,
            JsonElement clientData,
            CancellationToken cancellationToken = default)
        {
            ClientUpdateCount++;
            if (FailNextUpdateForClient == clientName)
            {
                FailNextUpdateForClient = null;
                throw new AdGuardIntegrationException("Test update failure.");
            }

            if (!_clients.ContainsKey(clientName))
            {
                throw new KeyNotFoundException(clientName);
            }

            _clients[clientName] = ParseClient(clientData);
            return Task.CompletedTask;
        }

        public Task SetUserRulesAsync(
            IReadOnlyList<string> newRules,
            CancellationToken cancellationToken = default)
        {
            UserRuleWriteCount++;
            _rules = newRules.ToArray();
            if (FailNextRuleWriteAfterApplying)
            {
                FailNextRuleWriteAfterApplying = false;
                throw new AdGuardIntegrationException("Test rule write failure.");
            }

            return Task.CompletedTask;
        }

        public void SetClientData(AdGuardClientInfo client) => _clients[client.Name] = client;

        public void SetRules(IReadOnlyList<string> rules) => _rules = rules.ToArray();

        private static AdGuardClientInfo ParseClient(JsonElement data)
        {
            var name = data.GetProperty("name").GetString()!;
            var identifiers = data.GetProperty("ids").EnumerateArray()
                .Select(value => value.GetString()!)
                .ToArray();
            var blockedServices = data.GetProperty("blocked_services").EnumerateArray()
                .Select(value => value.GetString()!)
                .ToArray();
            var schedule = data.GetProperty("blocked_services_schedule");
            return new AdGuardClientInfo(
                name,
                identifiers,
                data.GetProperty("use_global_blocked_services").GetBoolean(),
                blockedServices,
                schedule.ValueKind == JsonValueKind.Null ? null : schedule.Clone(),
                data.Clone());
        }
    }
}
