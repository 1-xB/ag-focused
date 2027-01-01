using System.Text.Json;
using AgFocused.Api.Contracts;
using AgFocused.Api.Data;
using AgFocused.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace AgFocused.Api.Profiles;

public sealed class ClientProfileService(AgFocusedDbContext dbContext)
{
    public async Task<ClientProfileDto> GetAsync(
        string clientName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientName);

        var profile = await dbContext.ClientProfiles
            .AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.ClientName == clientName,
                cancellationToken);
        return profile is null
            ? new ClientProfileDto([], [])
            : ToDto(profile);
    }

    public async Task<IReadOnlyDictionary<string, ClientProfileDto>> GetManyAsync(
        IReadOnlyCollection<string> clientNames,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clientNames);
        var names = clientNames.Distinct(StringComparer.Ordinal).ToArray();
        if (names.Length == 0)
        {
            return new Dictionary<string, ClientProfileDto>(StringComparer.Ordinal);
        }

        var profiles = await dbContext.ClientProfiles
            .AsNoTracking()
            .Where(profile => names.Contains(profile.ClientName))
            .ToDictionaryAsync(profile => profile.ClientName, cancellationToken);
        return names.ToDictionary(
            name => name,
            name => profiles.TryGetValue(name, out var profile)
                ? ToDto(profile)
                : new ClientProfileDto([], []),
            StringComparer.Ordinal);
    }

    public async Task<ClientProfileDto> SaveAsync(
        ClientProfileUpdateDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ClientName);
        ArgumentNullException.ThrowIfNull(request.Services);
        ArgumentNullException.ThrowIfNull(request.CustomDomains);
        if (request.Services.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException(
                "Service identifiers cannot be empty.",
                nameof(request.Services));
        }

        if (request.CustomDomains.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException(
                "Custom domains cannot be empty.",
                nameof(request.CustomDomains));
        }

        if (request.YoutubeNoFeed
            && request.Services.Contains("youtube", StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "YouTube cannot be fully blocked when 'YouTube without feed' is enabled.",
                nameof(request));
        }

        var profile = await dbContext.ClientProfiles.FindAsync(
            [request.ClientName],
            cancellationToken);
        if (profile is null)
        {
            profile = new ClientProfile { ClientName = request.ClientName };
            dbContext.ClientProfiles.Add(profile);
        }

        profile.ServicesJson = JsonSerializer.Serialize(request.Services);
        profile.CustomDomainsJson = JsonSerializer.Serialize(request.CustomDomains);
        profile.YoutubeNoFeed = request.YoutubeNoFeed;
        await dbContext.SaveChangesAsync(cancellationToken);
        return ToDto(profile);
    }

    private static ClientProfileDto ToDto(ClientProfile profile) =>
        new(
            JsonSerializer.Deserialize<List<string>>(profile.ServicesJson)
                ?? throw new InvalidDataException("Stored client services are not a JSON list."),
            JsonSerializer.Deserialize<List<string>>(profile.CustomDomainsJson)
                ?? throw new InvalidDataException("Stored custom domains are not a JSON list."),
            profile.YoutubeNoFeed);
}
