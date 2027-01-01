namespace AgFocused.Api.Profiles;

public sealed record ClientProfileUpdateDto(
    string ClientName,
    IReadOnlyList<string> Services,
    IReadOnlyList<string> CustomDomains,
    bool YoutubeNoFeed = false);
