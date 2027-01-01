using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AgFocused.Api.AdGuard;
using AgFocused.Api.Contracts;
using AgFocused.Api.Data;
using AgFocused.Api.Data.Entities;
using AgFocused.Api.Profiles;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace AgFocused.Api.Security;

public sealed class ExtensionTokenService(
    AgFocusedDbContext dbContext,
    IAdGuardClient adGuardClient,
    ClientProfileService profileService,
    TimeProvider timeProvider)
{
    public async Task<ExtensionTokenResponse> RotateAsync(
        string clientName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientName);
        if (await adGuardClient.GetClientAsync(clientName, cancellationToken) is null)
        {
            throw new KeyNotFoundException(
                $"Persistent AdGuard client '{clientName}' was not found.");
        }

        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var createdAt = timeProvider.GetUtcNow();
        var storedToken = await dbContext.ExtensionClientTokens.FindAsync(
            [clientName],
            cancellationToken);
        if (storedToken is null)
        {
            storedToken = new ExtensionClientToken { ClientName = clientName };
            dbContext.ExtensionClientTokens.Add(storedToken);
        }

        storedToken.TokenHash = HashToken(token);
        storedToken.CreatedAt = createdAt;
        await dbContext.SaveChangesAsync(cancellationToken);
        return new ExtensionTokenResponse(clientName, token, createdAt);
    }

    public async Task<bool> RevokeAsync(
        string clientName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientName);
        var storedToken = await dbContext.ExtensionClientTokens.FindAsync(
            [clientName],
            cancellationToken);
        if (storedToken is null)
        {
            return false;
        }

        dbContext.ExtensionClientTokens.Remove(storedToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<ExtensionTokenInfoDto> GetInfoAsync(
        string clientName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientName);
        var createdAt = await dbContext.ExtensionClientTokens
            .AsNoTracking()
            .Where(item => item.ClientName == clientName)
            .Select(item => (DateTimeOffset?)item.CreatedAt)
            .SingleOrDefaultAsync(cancellationToken);
        return new ExtensionTokenInfoDto(createdAt is not null, createdAt);
    }

    public async Task<ExtensionStatusDto?> GetStatusAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 128)
        {
            return null;
        }

        var tokenHash = HashToken(token);
        var clientName = await dbContext.ExtensionClientTokens
            .AsNoTracking()
            .Where(item => item.TokenHash == tokenHash)
            .Select(item => item.ClientName)
            .SingleOrDefaultAsync(cancellationToken);
        if (clientName is null)
        {
            return null;
        }

        var session = await dbContext.Sessions
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.ActiveSlot == 1, cancellationToken);
        if (session is null
            || session.Status != "active"
            || session.EndsAt <= timeProvider.GetUtcNow())
        {
            return new ExtensionStatusDto(false, null, false);
        }

        var clientNames = JsonSerializer.Deserialize<string[]>(session.ClientNamesJson)
            ?? throw new InvalidDataException("Stored focus session clients are not a JSON list.");
        if (!clientNames.Contains(clientName, StringComparer.Ordinal))
        {
            return new ExtensionStatusDto(false, null, false);
        }

        var profile = await profileService.GetAsync(clientName, cancellationToken);
        return new ExtensionStatusDto(
            true,
            session.EndsAt,
            profile.YoutubeNoFeed);
    }

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
