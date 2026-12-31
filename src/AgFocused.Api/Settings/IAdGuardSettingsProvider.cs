namespace AgFocused.Api.Settings;

public interface IAdGuardSettingsProvider
{
    Task<AdGuardConnectionSettings> GetConnectionSettingsAsync(
        CancellationToken cancellationToken = default);
}
