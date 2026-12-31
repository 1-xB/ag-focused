namespace AgFocused.Api.Contracts;

public sealed record FocusStatusDto(FocusSessionDto? Session);

public sealed record FocusSessionDto(
    Guid Id,
    FocusSessionState Status,
    DateTimeOffset StartedAt,
    DateTimeOffset EndsAt,
    IReadOnlyList<string> ClientNames,
    DateTimeOffset? StopRequestedAt,
    DateTimeOffset? StopConfirmAvailableAt,
    string? Warning);

public enum FocusSessionState
{
    Starting,
    Active,
    Restoring,
    Completed,
    Cancelled,
    Failed
}
