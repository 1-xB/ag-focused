namespace AgFocused.Api.Data.Entities;

public sealed class ExtensionClientToken
{
    public string ClientName { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}
