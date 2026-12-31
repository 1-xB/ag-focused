using AgFocused.Api.Data;
using AgFocused.Api.Data.Entities;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace AgFocused.Api.Settings;

public sealed class SettingsService(
    AgFocusedDbContext dbContext,
    IDataProtectionProvider dataProtectionProvider) : IAdGuardSettingsProvider
{
    private readonly IDataProtector _passwordProtector =
        dataProtectionProvider.CreateProtector("ag-focused/adguard-password/v1");

    public async Task<SettingsDto> GetAsync(CancellationToken cancellationToken = default)
    {
        var settings = await GetOrCreateAsync(cancellationToken);
        return ToDto(settings);
    }

    public async Task<SettingsDto> UpdateAsync(
        SettingsUpdateDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.UnlockDelaySeconds < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request.UnlockDelaySeconds),
                "Unlock delay cannot be negative.");
        }

        if (string.IsNullOrWhiteSpace(request.UnlockPromptText))
        {
            throw new ArgumentException(
                "Unlock prompt text cannot be empty.",
                nameof(request.UnlockPromptText));
        }

        var settings = await GetOrCreateAsync(cancellationToken);
        settings.AdGuardUrl = request.AdGuardUrl;
        settings.AdGuardUsername = request.AdGuardUsername;
        settings.UnlockDelaySeconds = request.UnlockDelaySeconds;
        settings.UnlockPromptText = request.UnlockPromptText;

        if (request.AdGuardPassword is not null)
        {
            settings.AdGuardPasswordEncrypted = request.AdGuardPassword.Length == 0
                ? null
                : _passwordProtector.Protect(request.AdGuardPassword);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return ToDto(settings);
    }

    public async Task<AdGuardConnectionSettings> GetConnectionSettingsAsync(
        CancellationToken cancellationToken = default)
    {
        var settings = await GetOrCreateAsync(cancellationToken);
        var password = settings.AdGuardPasswordEncrypted is null
            ? null
            : _passwordProtector.Unprotect(settings.AdGuardPasswordEncrypted);
        return new AdGuardConnectionSettings(
            settings.AdGuardUrl,
            settings.AdGuardUsername,
            password);
    }

    private async Task<AppSettings> GetOrCreateAsync(CancellationToken cancellationToken)
    {
        var settings = await dbContext.Settings.FindAsync(
            [AppSettings.SingletonId],
            cancellationToken);
        if (settings is not null)
        {
            return settings;
        }

        settings = new AppSettings();
        dbContext.Settings.Add(settings);
        await dbContext.SaveChangesAsync(cancellationToken);
        return settings;
    }

    private static SettingsDto ToDto(AppSettings settings) =>
        new(
            settings.AdGuardUrl,
            settings.AdGuardUsername,
            settings.AdGuardPasswordEncrypted is not null,
            settings.UnlockDelaySeconds,
            settings.UnlockPromptText);
}
