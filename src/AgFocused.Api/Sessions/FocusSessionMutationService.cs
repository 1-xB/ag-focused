using System.Text.Json;
using System.Text.Json.Nodes;
using AgFocused.Api.AdGuard;
using AgFocused.Api.Contracts;
using AgFocused.Api.Data;
using AgFocused.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace AgFocused.Api.Sessions;

public sealed class FocusSessionMutationService(
    AgFocusedDbContext dbContext,
    IAdGuardClient adGuardClient)
{
    public async Task ApplyAsync(
        FocusMutationPlan plan,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (await dbContext.Sessions.AnyAsync(
                session => session.Id == plan.SessionId,
                cancellationToken))
        {
            throw new InvalidOperationException(
                $"Focus session '{plan.SessionId}' already exists.");
        }

        var snapshot = new SessionMutationSnapshot(
            plan.Clients,
            plan.OriginalUserRules,
            plan.PlannedUserRules,
            plan.GeneratedDomainRules,
            plan.GlobalBlockedServicesSnapshot);
        var session = new FocusSession
        {
            Id = plan.SessionId,
            StartedAt = plan.StartedAt,
            EndsAt = plan.EndsAt,
            ClientNamesJson = JsonSerializer.Serialize(
                plan.Clients.Select(client => client.ClientName).ToArray()),
            SnapshotsJson = JsonSerializer.Serialize(snapshot),
            AppliedChangesJson = JsonSerializer.Serialize(EmptyAppliedState()),
            Status = FocusSessionState.Starting.ToString().ToLowerInvariant(),
            ActiveSlot = 1
        };
        dbContext.Sessions.Add(session);
        await dbContext.SaveChangesAsync(cancellationToken);

        var applied = EmptyAppliedState();
        try
        {
            await VerifyPlanIsCurrentAsync(plan, cancellationToken);

            foreach (var clientPlan in plan.Clients)
            {
                if (JsonEquals(clientPlan.OriginalData, clientPlan.PlannedData))
                {
                    continue;
                }

                var current = await adGuardClient.GetClientAsync(
                    clientPlan.ClientName,
                    cancellationToken);
                if (current is null || !JsonEquals(current.RawData, clientPlan.OriginalData))
                {
                    throw new InvalidOperationException(
                        $"AdGuard client '{clientPlan.ClientName}' changed after the focus plan was created.");
                }

                var appliedClient = new AppliedClientMutation(
                    clientPlan.ClientName,
                    clientPlan.AddedServices,
                    clientPlan.PlannedBlockedServices,
                    clientPlan.OriginalUseGlobalBlockedServices,
                    ApplyConfirmed: false,
                    Restored: false);
                applied = applied with
                {
                    Clients = applied.Clients.Append(appliedClient).ToArray()
                };
                await SaveAppliedStateAsync(session, applied, cancellationToken);

                await adGuardClient.UpdateClientAsync(
                    clientPlan.ClientName,
                    clientPlan.PlannedData,
                    cancellationToken);

                applied = ReplaceClientMutation(
                    applied,
                    clientPlan.ClientName,
                    client => client with { ApplyConfirmed = true });
                await SaveAppliedStateAsync(session, applied, cancellationToken);
            }

            if (plan.GeneratedDomainRules.Count > 0)
            {
                var currentRules = await adGuardClient.GetUserRulesAsync(cancellationToken);
                var rulesWithSessionBlock = SessionRuleBlock.Append(
                    currentRules,
                    plan.GeneratedDomainRules);
                applied = applied with { UserRulesAttempted = true };
                await SaveAppliedStateAsync(session, applied, cancellationToken);

                await adGuardClient.SetUserRulesAsync(rulesWithSessionBlock, cancellationToken);
                applied = applied with { UserRulesApplied = true };
                await SaveAppliedStateAsync(session, applied, cancellationToken);
            }

            FocusSessionStatusTransitions.Transition(session, FocusSessionState.Active);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception applyException)
        {
            try
            {
                await RestoreAsync(
                    plan.SessionId,
                    FocusSessionFinalStatus.Failed,
                    CancellationToken.None);
            }
            catch (Exception restoreException)
            {
                throw new FocusMutationException(
                    $"Applying focus session '{plan.SessionId}' failed and rollback also failed.",
                    applyException,
                    restoreException);
            }

            throw;
        }
    }

    public async Task RestoreAsync(
        Guid sessionId,
        FocusSessionFinalStatus finalStatus = FocusSessionFinalStatus.Completed,
        CancellationToken cancellationToken = default,
        string? endReason = null)
    {
        var session = await dbContext.Sessions.SingleOrDefaultAsync(
            item => item.Id == sessionId,
            cancellationToken)
            ?? throw new KeyNotFoundException($"Focus session '{sessionId}' was not found.");
        var currentStatus = FocusSessionStatusTransitions.Parse(session.Status);
        if (currentStatus is FocusSessionState.Completed
            or FocusSessionState.Cancelled
            or FocusSessionState.Failed)
        {
            return;
        }

        if (endReason is not null)
        {
            if (endReason is not ("timer" or "user"))
            {
                throw new ArgumentException(
                    "Focus session end reason must be 'timer' or 'user'.",
                    nameof(endReason));
            }

            session.EndReason = endReason;
        }
        else if (session.EndReason is null)
        {
            session.EndReason = finalStatus switch
            {
                FocusSessionFinalStatus.Completed => "timer",
                FocusSessionFinalStatus.Cancelled => "user",
                FocusSessionFinalStatus.Failed => null,
                _ => throw new ArgumentOutOfRangeException(nameof(finalStatus))
            };
        }

        if (currentStatus != FocusSessionState.Restoring)
        {
            FocusSessionStatusTransitions.Transition(session, FocusSessionState.Restoring);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var snapshot = Deserialize<SessionMutationSnapshot>(session.SnapshotsJson);
        var applied = Deserialize<AppliedMutationState>(session.AppliedChangesJson);
        var clientSnapshots = snapshot.Clients.ToDictionary(
            client => client.ClientName,
            StringComparer.Ordinal);

        foreach (var appliedClient in applied.Clients.Where(client => !client.Restored).ToArray())
        {
            var clientSnapshot = clientSnapshots[appliedClient.ClientName];
            var current = await adGuardClient.GetClientAsync(
                appliedClient.ClientName,
                cancellationToken);
            if (current is null)
            {
                applied = ReplaceClientMutation(
                    applied,
                    appliedClient.ClientName,
                    client => client with { Restored = true });
                await SaveAppliedStateAsync(session, applied, cancellationToken);
                continue;
            }

            if (!appliedClient.ApplyConfirmed
                && !LooksLikePlanWasApplied(current, clientSnapshot, appliedClient))
            {
                applied = ReplaceClientMutation(
                    applied,
                    appliedClient.ClientName,
                    client => client with { Restored = true });
                await SaveAppliedStateAsync(session, applied, cancellationToken);
                continue;
            }

            var restoredData = BuildRestoredClientData(current, clientSnapshot, appliedClient);
            if (!JsonEquals(current.RawData, restoredData))
            {
                await adGuardClient.UpdateClientAsync(
                    appliedClient.ClientName,
                    restoredData,
                    cancellationToken);
            }

            applied = ReplaceClientMutation(
                applied,
                appliedClient.ClientName,
                client => client with { Restored = true });
            await SaveAppliedStateAsync(session, applied, cancellationToken);
        }

        if (applied.UserRulesAttempted && !applied.UserRulesRestored)
        {
            var currentRules = await adGuardClient.GetUserRulesAsync(cancellationToken);
            var restoredRules = SessionRuleBlock.Remove(currentRules);
            if (!currentRules.SequenceEqual(restoredRules, StringComparer.Ordinal))
            {
                await adGuardClient.SetUserRulesAsync(restoredRules, cancellationToken);
            }

            applied = applied with { UserRulesRestored = true };
            await SaveAppliedStateAsync(session, applied, cancellationToken);
        }

        FocusSessionStatusTransitions.Transition(
            session,
            Enum.Parse<FocusSessionState>(finalStatus.ToString()));
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task VerifyPlanIsCurrentAsync(
        FocusMutationPlan plan,
        CancellationToken cancellationToken)
    {
        var currentClients = await adGuardClient.GetClientsAsync(cancellationToken);
        var currentByName = currentClients.ToDictionary(
            client => client.Name,
            StringComparer.Ordinal);
        foreach (var clientPlan in plan.Clients)
        {
            if (!currentByName.TryGetValue(clientPlan.ClientName, out var current)
                || !JsonEquals(current.RawData, clientPlan.OriginalData))
            {
                throw new InvalidOperationException(
                    $"AdGuard client '{clientPlan.ClientName}' changed after the focus plan was created.");
            }
        }

        if (plan.Clients.Any(client => client.OriginalUseGlobalBlockedServices))
        {
            var currentGlobalServices = await adGuardClient.GetGlobalBlockedServicesAsync(
                cancellationToken);
            if (!currentGlobalServices.Ids.SequenceEqual(
                    plan.GlobalBlockedServicesSnapshot,
                    StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "AdGuard global blocked services changed after the focus plan was created.");
            }
        }
    }

    private async Task SaveAppliedStateAsync(
        FocusSession session,
        AppliedMutationState applied,
        CancellationToken cancellationToken)
    {
        session.AppliedChangesJson = JsonSerializer.Serialize(applied);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static JsonElement BuildRestoredClientData(
        AdGuardClientInfo current,
        ClientMutationPlan snapshot,
        AppliedClientMutation applied)
    {
        if (applied.OriginalUseGlobalBlockedServices
            && current.UseGlobalBlockedServices == true)
        {
            return current.RawData;
        }

        var data = JsonNode.Parse(current.RawData.GetRawText()) as JsonObject
            ?? throw new InvalidDataException(
                $"AdGuard client '{current.Name}' did not contain a JSON object.");
        var unchangedSessionState =
            current.UseGlobalBlockedServices == false
            && current.BlockedServices.SequenceEqual(
                applied.PlannedBlockedServices,
                StringComparer.OrdinalIgnoreCase)
            && IsScheduleCleared(current.RawData);

        if (applied.OriginalUseGlobalBlockedServices && unchangedSessionState)
        {
            RestoreProperty(data, snapshot.OriginalData, "use_global_blocked_services");
            RestoreProperty(data, snapshot.OriginalData, "blocked_services");
            RestoreProperty(data, snapshot.OriginalData, "blocked_services_schedule");
        }
        else
        {
            var addedServices = applied.AddedServices.ToHashSet(StringComparer.OrdinalIgnoreCase);
            data["blocked_services"] = JsonSerializer.SerializeToNode(
                current.BlockedServices.Where(service => !addedServices.Contains(service)).ToArray());
            if (IsScheduleCleared(current.RawData))
            {
                RestoreProperty(data, snapshot.OriginalData, "blocked_services_schedule");
            }
        }

        using var document = JsonDocument.Parse(data.ToJsonString());
        return document.RootElement.Clone();
    }

    private static bool LooksLikePlanWasApplied(
        AdGuardClientInfo current,
        ClientMutationPlan snapshot,
        AppliedClientMutation applied) =>
        current.UseGlobalBlockedServices == false
        && IsScheduleCleared(current.RawData)
        && (snapshot.OriginalUseGlobalBlockedServices
            || snapshot.OriginalBlockedServicesSchedule is not null
            || applied.AddedServices.Any(service =>
                current.BlockedServices.Contains(service, StringComparer.OrdinalIgnoreCase)));

    private static bool IsScheduleCleared(JsonElement clientData) =>
        !clientData.TryGetProperty("blocked_services_schedule", out var schedule)
        || schedule.ValueKind == JsonValueKind.Null;

    private static void RestoreProperty(
        JsonObject destination,
        JsonElement original,
        string propertyName)
    {
        if (!original.TryGetProperty(propertyName, out var value))
        {
            destination.Remove(propertyName);
            return;
        }

        destination[propertyName] = JsonNode.Parse(value.GetRawText());
    }

    private static AppliedMutationState ReplaceClientMutation(
        AppliedMutationState state,
        string clientName,
        Func<AppliedClientMutation, AppliedClientMutation> update) =>
        state with
        {
            Clients = state.Clients
                .Select(client => client.ClientName == clientName ? update(client) : client)
                .ToArray()
        };

    private static bool JsonEquals(JsonElement left, JsonElement right) =>
        JsonNode.DeepEquals(
            JsonNode.Parse(left.GetRawText()),
            JsonNode.Parse(right.GetRawText()));

    private static AppliedMutationState EmptyAppliedState() =>
        new([], UserRulesAttempted: false, UserRulesApplied: false, UserRulesRestored: false);

    private static T Deserialize<T>(string json) =>
        JsonSerializer.Deserialize<T>(json)
        ?? throw new InvalidDataException($"Stored {typeof(T).Name} data is invalid.");
}
