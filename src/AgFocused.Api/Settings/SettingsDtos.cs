namespace AgFocused.Api.Settings;

public sealed record SettingsDto(
    string? AdGuardUrl,
    string? AdGuardUsername,
    bool AdGuardPasswordConfigured,
    int UnlockDelaySeconds,
    string UnlockPromptText);

public sealed record SettingsUpdateDto(
    string? AdGuardUrl,
    string? AdGuardUsername,
    string? AdGuardPassword,
    int UnlockDelaySeconds,
    string UnlockPromptText);

public sealed record AdGuardConnectionSettings(
    string? Url,
    string? Username,
    string? Password);
