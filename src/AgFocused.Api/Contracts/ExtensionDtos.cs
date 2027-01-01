namespace AgFocused.Api.Contracts;

public sealed record ExtensionTokenRequest(string ClientName);

public sealed record ExtensionTokenResponse(
    string ClientName,
    string Token,
    DateTimeOffset CreatedAt);

public sealed record ExtensionTokenInfoDto(bool Configured, DateTimeOffset? CreatedAt);

public sealed record ExtensionStatusDto(
    bool Active,
    DateTimeOffset? EndsAt,
    bool YoutubeNoFeed);
