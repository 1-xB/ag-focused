using System.Text.Json;
using AgFocused.Api.Data;
using AgFocused.Api.Data.Entities;
using AgFocused.Api.Profiles;
using AgFocused.Api.Settings;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AgFocused.Tests;

public sealed class PersistenceTests
{
    [Fact]
    public async Task InitialMigrationCreatesSettingsAndClientProfileTables()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var dbContext = CreateDbContext(connection);

        await dbContext.Database.MigrateAsync();
        var appliedMigrations = await dbContext.Database.GetAppliedMigrationsAsync();
        var tables = await ReadTableNamesAsync(connection);

        Assert.Equal(4, appliedMigrations.Count());
        Assert.Contains("settings", tables);
        Assert.Contains("client_profiles", tables);
        Assert.Contains("extension_client_tokens", tables);
        Assert.Contains("sessions", tables);
    }

    [Fact]
    public async Task ActiveSessionMigrationReservesSlotForExistingSession()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var dbContext = CreateDbContext(connection);
        await dbContext.Database.MigrateAsync("20261231155531_AddFocusSessions");

        await using (var insert = connection.CreateCommand())
        {
            insert.CommandText = """
                INSERT INTO sessions
                    (id, started_at, ends_at, clients, snapshots_json, applied_changes_json, status)
                VALUES
                    ('00000000-0000-0000-0000-000000000001',
                     '2026-12-31T16:00:00+00:00',
                     '2026-12-31T16:25:00+00:00',
                     '[]', '{}', '{}', 'active')
                """;
            await insert.ExecuteNonQueryAsync();
        }

        await dbContext.Database.MigrateAsync();
        await using var read = connection.CreateCommand();
        read.CommandText = """
            SELECT active_slot FROM sessions
            WHERE id = '00000000-0000-0000-0000-000000000001'
            """;

        Assert.Equal(1L, await read.ExecuteScalarAsync());
    }

    [Fact]
    public async Task SettingsEncryptPasswordAndNeverReturnItInPublicDto()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var dbContext = CreateDbContext(connection);
        await dbContext.Database.MigrateAsync();
        var service = new SettingsService(dbContext, new EphemeralDataProtectionProvider());

        var saved = await service.UpdateAsync(new SettingsUpdateDto(
            "http://adguard.local:3000",
            "admin",
            "secret-password",
            45,
            "Czy na pewno?"));
        var persisted = await dbContext.Settings.SingleAsync();
        var publicJson = JsonSerializer.Serialize(saved);
        var connectionSettings = await service.GetConnectionSettingsAsync();

        Assert.True(saved.AdGuardPasswordConfigured);
        Assert.DoesNotContain("secret-password", publicJson);
        Assert.NotEqual("secret-password", persisted.AdGuardPasswordEncrypted);
        Assert.Equal("secret-password", connectionSettings.Password);
        Assert.Equal(45, saved.UnlockDelaySeconds);
    }

    [Fact]
    public async Task UpdatingSettingsWithoutPasswordPreservesStoredPassword()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var dbContext = CreateDbContext(connection);
        await dbContext.Database.MigrateAsync();
        var service = new SettingsService(dbContext, new EphemeralDataProtectionProvider());
        await service.UpdateAsync(new SettingsUpdateDto(
            "http://adguard.local:3000",
            "admin",
            "secret-password",
            30,
            AppSettings.DefaultUnlockPromptText));

        await service.UpdateAsync(new SettingsUpdateDto(
            "http://adguard-new.local:3000",
            "admin",
            null,
            30,
            AppSettings.DefaultUnlockPromptText));
        var connectionSettings = await service.GetConnectionSettingsAsync();

        Assert.Equal("http://adguard-new.local:3000", connectionSettings.Url);
        Assert.Equal("secret-password", connectionSettings.Password);
    }

    [Fact]
    public async Task ClientProfilePersistsAndReplacesServicesAndDomains()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var dbContext = CreateDbContext(connection);
        await dbContext.Database.MigrateAsync();
        var service = new ClientProfileService(dbContext);

        await service.SaveAsync(new ClientProfileUpdateDto(
            "Telefon",
            ["youtube"],
            ["example.org"]));
        var updated = await service.SaveAsync(new ClientProfileUpdateDto(
            "Telefon",
            ["youtube", "reddit"],
            ["example.org", "example.net"]));
        var loaded = await service.GetAsync("Telefon");

        Assert.Equal(["youtube", "reddit"], updated.Services);
        Assert.Equal(["example.org", "example.net"], loaded.CustomDomains);
        Assert.Equal(["youtube", "reddit"], loaded.Services);
    }

    [Fact]
    public async Task ClientProfilePersistsYoutubeNoFeedAndRejectsFullYoutubeBlock()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var dbContext = CreateDbContext(connection);
        await dbContext.Database.MigrateAsync();
        var service = new ClientProfileService(dbContext);

        var saved = await service.SaveAsync(new ClientProfileUpdateDto(
            "Laptop",
            ["instagram"],
            ["focus.example"],
            YoutubeNoFeed: true));

        Assert.True(saved.YoutubeNoFeed);
        Assert.True((await service.GetAsync("Laptop")).YoutubeNoFeed);
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(
            new ClientProfileUpdateDto("Laptop", ["YouTube"], [], YoutubeNoFeed: true)));
    }

    [Fact]
    public async Task YoutubeNoFeedMigrationAddsDisabledSettingToExistingProfiles()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var dbContext = CreateDbContext(connection);
        await dbContext.Database.MigrateAsync("20261231160755_AddFocusSessionActiveSlot");

        await using (var insert = connection.CreateCommand())
        {
            insert.CommandText = """
                INSERT INTO client_profiles (client_name, services, custom_domains)
                VALUES ('Laptop', '["youtube"]', '[]')
                """;
            await insert.ExecuteNonQueryAsync();
        }

        await dbContext.Database.MigrateAsync();
        var profile = await new ClientProfileService(dbContext).GetAsync("Laptop");

        Assert.False(profile.YoutubeNoFeed);
    }

    private static AgFocusedDbContext CreateDbContext(SqliteConnection connection)
    {
        var options = new DbContextOptionsBuilder<AgFocusedDbContext>()
            .UseSqlite(connection)
            .Options;
        return new AgFocusedDbContext(options);
    }

    private static async Task<IReadOnlyList<string>> ReadTableNamesAsync(
        SqliteConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table'";
        await using var reader = await command.ExecuteReaderAsync();
        var names = new List<string>();
        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }
}
