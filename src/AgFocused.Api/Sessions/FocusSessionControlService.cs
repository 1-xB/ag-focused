using System.Text.Json;
using AgFocused.Api.Contracts;
using AgFocused.Api.Data;
using AgFocused.Api.Data.Entities;
using AgFocused.Api.Settings;
using Microsoft.EntityFrameworkCore;

namespace AgFocused.Api.Sessions;

public sealed class StopConfirmationTooEarlyException(DateTimeOffset availableAt)
    : Exception($"Session stop confirmation is available at {availableAt:O}.")
{
    public DateTimeOffset AvailableAt { get; } = availableAt;
}

public sealed class FocusSessionControlService(
    AgFocusedDbContext dbContext,
    SettingsService settingsService,
    FocusSessionMutationService mutationService,
    FocusSessionOperationGate operationGate,
    TimeProvider timeProvider)
{
    public async Task<FocusStatusDto> GetStatusAsync(
        CancellationToken cancellationToken = default)
    {
        var session = await dbContext.Sessions.SingleOrDefaultAsync(
            item => item.ActiveSlot == 1,
            cancellationToken);
        return session is null
            ? new FocusStatusDto(null)
            : new FocusStatusDto(await ToDtoAsync(session, cancellationToken));
    }

    public Task<FocusStatusDto> RequestStopAsync(
        CancellationToken cancellationToken = default) =>
        operationGate.RunExclusiveAsync(async () =>
        {
            var session = await GetActiveSessionAsync(cancellationToken);
            session.StopRequestedAt ??= timeProvider.GetUtcNow();
            await dbContext.SaveChangesAsync(cancellationToken);
            return new FocusStatusDto(await ToDtoAsync(session, cancellationToken));
        }, cancellationToken);

    public Task<FocusStatusDto> CancelStopAsync(
        CancellationToken cancellationToken = default) =>
        operationGate.RunExclusiveAsync(async () =>
        {
            var session = await GetActiveSessionAsync(cancellationToken);
            session.StopRequestedAt = null;
            await dbContext.SaveChangesAsync(cancellationToken);
            return new FocusStatusDto(await ToDtoAsync(session, cancellationToken));
        }, cancellationToken);

    public Task ConfirmStopAsync(CancellationToken cancellationToken = default) =>
        operationGate.RunExclusiveAsync(async () =>
        {
            var session = await GetActiveSessionAsync(cancellationToken);
            if (session.StopRequestedAt is not { } requestedAt)
            {
                throw new InvalidOperationException("A stop request has not been made.");
            }

            var settings = await settingsService.GetAsync(cancellationToken);
            var confirmAvailableAt = requestedAt.AddSeconds(settings.UnlockDelaySeconds);
            if (timeProvider.GetUtcNow() < confirmAvailableAt)
            {
                throw new StopConfirmationTooEarlyException(confirmAvailableAt);
            }

            await mutationService.RestoreAsync(
                session.Id,
                FocusSessionFinalStatus.Cancelled,
                cancellationToken,
                endReason: "user");
            return true;
        }, cancellationToken);

    private async Task<FocusSession> GetActiveSessionAsync(CancellationToken cancellationToken)
    {
        var session = await dbContext.Sessions.SingleOrDefaultAsync(
            item => item.ActiveSlot == 1,
            cancellationToken)
            ?? throw new InvalidOperationException("There is no active focus session.");
        if (FocusSessionStatusTransitions.Parse(session.Status) != FocusSessionState.Active)
        {
            throw new InvalidOperationException(
                $"Focus session cannot be controlled while it is '{session.Status}'.");
        }

        return session;
    }

    private async Task<FocusSessionDto> ToDtoAsync(
        FocusSession session,
        CancellationToken cancellationToken)
    {
        var clientNames = JsonSerializer.Deserialize<string[]>(session.ClientNamesJson)
            ?? throw new InvalidDataException("Stored focus session client names are invalid.");
        var settings = await settingsService.GetAsync(cancellationToken);
        var confirmAvailableAt = session.StopRequestedAt?.AddSeconds(
            settings.UnlockDelaySeconds);
        var status = FocusSessionStatusTransitions.Parse(session.Status);
        return new FocusSessionDto(
            session.Id,
            status,
            session.StartedAt,
            session.EndsAt,
            clientNames,
            session.StopRequestedAt,
            confirmAvailableAt,
            status == FocusSessionState.Restoring
                ? "Przywracanie blokad nie powiodło się; serwer ponawia próbę."
                : null);
    }
}
