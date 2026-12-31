namespace AgFocused.Api.Sessions;

public sealed record FocusStartRequest(
    int DurationMinutes,
    IReadOnlyList<FocusClientSelection> Clients);
