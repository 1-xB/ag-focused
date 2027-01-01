using System.Text.Json;
using AgFocused.Api.Contracts;

namespace AgFocused.Api.Sessions;

public sealed record FocusClientSelection(
    string ClientName,
    IReadOnlyList<string> Services,
    IReadOnlyList<string> CustomDomains,
    bool YoutubeNoFeed = false);

public sealed record FocusMutationPlan(
    Guid SessionId,
    DateTimeOffset StartedAt,
    DateTimeOffset EndsAt,
    IReadOnlyList<ClientMutationPlan> Clients,
    IReadOnlyList<string> OriginalUserRules,
    IReadOnlyList<string> PlannedUserRules,
    IReadOnlyList<string> GeneratedDomainRules,
    IReadOnlyList<string> GlobalBlockedServicesSnapshot);

public sealed record ClientMutationPlan(
    string ClientName,
    JsonElement OriginalData,
    JsonElement PlannedData,
    bool OriginalUseGlobalBlockedServices,
    IReadOnlyList<string> OriginalBlockedServices,
    JsonElement? OriginalBlockedServicesSchedule,
    IReadOnlyList<string> AddedServices,
    IReadOnlyList<string> PlannedBlockedServices);

public enum FocusSessionFinalStatus
{
    Completed,
    Cancelled,
    Failed
}

public static class FocusSessionStatusTransitions
{
    private static readonly IReadOnlyDictionary<FocusSessionState, FocusSessionState[]> AllowedTransitions =
        new Dictionary<FocusSessionState, FocusSessionState[]>
        {
            [FocusSessionState.Starting] = [FocusSessionState.Active, FocusSessionState.Restoring],
            [FocusSessionState.Active] = [FocusSessionState.Restoring],
            [FocusSessionState.Restoring] =
                [FocusSessionState.Completed, FocusSessionState.Cancelled, FocusSessionState.Failed],
            [FocusSessionState.Completed] = [],
            [FocusSessionState.Cancelled] = [],
            [FocusSessionState.Failed] = []
        };

    public static void Transition(
        AgFocused.Api.Data.Entities.FocusSession session,
        FocusSessionState nextStatus)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!Enum.TryParse<FocusSessionState>(session.Status, ignoreCase: true, out var currentStatus)
            || !AllowedTransitions.TryGetValue(currentStatus, out var allowed)
            || !allowed.Contains(nextStatus))
        {
            throw new InvalidOperationException(
                $"Focus session cannot transition from '{session.Status}' to '{nextStatus}'.");
        }

        session.Status = nextStatus.ToString().ToLowerInvariant();
        session.ActiveSlot = nextStatus is FocusSessionState.Completed
            or FocusSessionState.Cancelled
            or FocusSessionState.Failed
                ? null
                : 1;
    }

    public static FocusSessionState Parse(string status) =>
        Enum.TryParse<FocusSessionState>(status, ignoreCase: true, out var parsed)
            && Enum.IsDefined(parsed)
            ? parsed
            : throw new InvalidDataException($"Unknown focus session status '{status}'.");
}

public sealed record SessionMutationSnapshot(
    IReadOnlyList<ClientMutationPlan> Clients,
    IReadOnlyList<string> OriginalUserRules,
    IReadOnlyList<string> PlannedUserRules,
    IReadOnlyList<string> GeneratedDomainRules,
    IReadOnlyList<string> GlobalBlockedServices);

public sealed record AppliedMutationState(
    IReadOnlyList<AppliedClientMutation> Clients,
    bool UserRulesAttempted,
    bool UserRulesApplied,
    bool UserRulesRestored);

public sealed record AppliedClientMutation(
    string ClientName,
    IReadOnlyList<string> AddedServices,
    IReadOnlyList<string> PlannedBlockedServices,
    bool OriginalUseGlobalBlockedServices,
    bool ApplyConfirmed,
    bool Restored);

public sealed class FocusMutationException(
    string message,
    Exception applyException,
    Exception restoreException)
    : Exception(message, new AggregateException(applyException, restoreException))
{
    public Exception ApplyException { get; } = applyException;
    public Exception RestoreException { get; } = restoreException;
}
