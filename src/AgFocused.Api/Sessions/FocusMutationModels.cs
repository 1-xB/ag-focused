using System.Text.Json;

namespace AgFocused.Api.Sessions;

public sealed record FocusClientSelection(
    string ClientName,
    IReadOnlyList<string> Services,
    IReadOnlyList<string> CustomDomains);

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
