using System.Text.Json;

namespace AgFocused.Api.AdGuard;

public sealed record AdGuardClientInfo(
    string Name,
    IReadOnlyList<string> Identifiers,
    bool? UseGlobalBlockedServices,
    IReadOnlyList<string> BlockedServices,
    JsonElement? BlockedServicesSchedule,
    JsonElement RawData);
