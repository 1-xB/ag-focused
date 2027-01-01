namespace AgFocused.Api.Contracts;

public sealed record ClientListDto(
    IReadOnlyList<ClientDto> Clients,
    DateTimeOffset? LastSynchronizedAt);

public sealed record ClientDto(
    string Name,
    IReadOnlyList<string> Identifiers,
    ClientProfileDto Profile);

public sealed record ClientProfileDto(
    IReadOnlyList<string> Services,
    IReadOnlyList<string> CustomDomains,
    bool YoutubeNoFeed = false);

public sealed record BlockedServiceDto(string Id, string Name);
