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
    public int? ActiveSlot { get; set; } = 1;
    public string? EndReason { get; set; }
    public DateTimeOffset? StopRequestedAt { get; set; }
}
