namespace AgFocused.Api.Data.Entities;

public sealed class AppSettings
{
    public const int SingletonId = 1;
    public const int DefaultUnlockDelaySeconds = 30;
    public const string DefaultUnlockPromptText = "Czy na pewno chcesz zakończyć tryb skupienia?";

    public int Id { get; set; } = SingletonId;
    public string? AdGuardUrl { get; set; }
    public string? AdGuardUsername { get; set; }
    public string? AdGuardPasswordEncrypted { get; set; }
    public int UnlockDelaySeconds { get; set; } = DefaultUnlockDelaySeconds;
    public string UnlockPromptText { get; set; } = DefaultUnlockPromptText;
    public string? AdminPasswordHash { get; set; }
}
