namespace AgFocused.Api.Data.Entities;

public sealed class FocusSession
{
    public Guid Id { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public string ClientNamesJson { get; set; } = "[]";
    public string SnapshotsJson { get; set; } = "{}";
    public string AppliedChangesJson { get; set; } = "{}";
    public string Status { get; set; } = "starting";
    public string? EndReason { get; set; }
    public DateTimeOffset? StopRequestedAt { get; set; }
}
