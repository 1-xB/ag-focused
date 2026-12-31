using AgFocused.Api.Data;
using AgFocused.Api.Data.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AgFocused.Api.Security;

public sealed class AdminAuthenticationService(
    AgFocusedDbContext dbContext,
    IPasswordHasher<AppSettings> passwordHasher)
{
    public async Task<bool> IsConfiguredAsync(CancellationToken cancellationToken = default) =>
        await dbContext.Settings
            .AnyAsync(settings => settings.AdminPasswordHash != null, cancellationToken);

    public async Task<bool> SetupAsync(
        string password,
        CancellationToken cancellationToken = default)
    {
        ValidatePassword(password);
        var existing = await dbContext.Settings.SingleOrDefaultAsync(
            settings => settings.Id == AppSettings.SingletonId,
            cancellationToken);
        if (existing is not null)
        {
            if (existing.AdminPasswordHash is not null)
            {
                return false;
            }

            var passwordHash = passwordHasher.HashPassword(existing, password);
            var updated = await dbContext.Settings
                .Where(settings =>
                    settings.Id == AppSettings.SingletonId
                    && settings.AdminPasswordHash == null)
                .ExecuteUpdateAsync(
                    updates => updates.SetProperty(
                        settings => settings.AdminPasswordHash,
                        passwordHash),
                    cancellationToken);
            return updated == 1;
        }

        var settings = new AppSettings
        {
            AdminPasswordHash = passwordHasher.HashPassword(new AppSettings(), password)
        };
        dbContext.Settings.Add(settings);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqliteException { SqliteErrorCode: 19 })
        {
            dbContext.Entry(settings).State = EntityState.Detached;
            if (await IsConfiguredAsync(cancellationToken))
            {
                return false;
            }

            throw;
        }
    }

    public async Task<bool> VerifyPasswordAsync(
        string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(password);
        var settings = await dbContext.Settings.SingleOrDefaultAsync(
            item => item.Id == AppSettings.SingletonId,
            cancellationToken);
        if (settings?.AdminPasswordHash is not { } passwordHash)
        {
            return false;
        }

        var verification = passwordHasher.VerifyHashedPassword(
            settings,
            passwordHash,
            password);
        if (verification is PasswordVerificationResult.Failed)
        {
            return false;
        }

        if (verification is PasswordVerificationResult.SuccessRehashNeeded)
        {
            settings.AdminPasswordHash = passwordHasher.HashPassword(settings, password);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return true;
    }

    private static void ValidatePassword(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length is < 12 or > 256)
        {
            throw new ArgumentException(
                "Administrator password must contain between 12 and 256 characters.",
                nameof(password));
        }
    }
}
