using System.Text.Json;

namespace AgFocused.Api.AdGuard;

public sealed record AdGuardBlockedServicesInfo(
    IReadOnlyList<string> Ids,
    JsonElement? Schedule);
