using AgFocused.Api.Contracts;
using AgFocused.Api.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AgFocused.Api.Sessions;

public sealed class FocusSessionOperationGate
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    public async Task<T> RunExclusiveAsync<T>(
        Func<Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            return await operation();
        }
        finally
        {
            _semaphore.Release();
        }
    }
}

public sealed class FocusSessionLifecycleService(
    AgFocusedDbContext dbContext,
    FocusMutationPlanner planner,
    FocusSessionMutationService mutationService,
    FocusSessionOperationGate operationGate,
    TimeProvider timeProvider)
{
    public Task<FocusMutationPlan> StartAsync(
        TimeSpan duration,
        IReadOnlyList<FocusClientSelection> clients,
        CancellationToken cancellationToken = default)
    {
        if (duration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(duration),
                "Focus session duration must be greater than zero.");
        }

        ArgumentNullException.ThrowIfNull(clients);
        return operationGate.RunExclusiveAsync(async () =>
        {
            if (await dbContext.Sessions.AnyAsync(
                    session => session.ActiveSlot == 1,
                    cancellationToken))
            {
                throw new InvalidOperationException("A focus session is already in progress.");
            }

            var startedAt = timeProvider.GetUtcNow();
            DateTimeOffset endsAt;
            try
            {
                endsAt = startedAt.Add(duration);
            }
            catch (ArgumentOutOfRangeException)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(duration),
                    duration,
                    "Focus session end time is outside the supported date range.");
            }

            var plan = await planner.CreatePlanAsync(
                Guid.NewGuid(),
                startedAt,
                endsAt,
                clients,
                cancellationToken);
            try
            {
                await mutationService.ApplyAsync(plan, cancellationToken);
            }
            catch (DbUpdateException exception) when (
                exception.InnerException is SqliteException { SqliteExtendedErrorCode: 2067 })
            {
                if (await dbContext.Sessions.AnyAsync(
                        session => session.ActiveSlot == 1,
                        cancellationToken))
                {
                    throw new InvalidOperationException(
                        "A focus session is already in progress.",
                        exception);
                }

                throw;
            }

            return plan;
        }, cancellationToken);
    }
}

public sealed class FocusSessionRecoveryService(
    AgFocusedDbContext dbContext,
    FocusSessionMutationService mutationService,
    FocusSessionOperationGate operationGate,
    TimeProvider timeProvider)
{
    private static readonly string[] TerminalStatuses = ["completed", "cancelled", "failed"];

    public Task<int> RecoverAsync(CancellationToken cancellationToken = default) =>
        operationGate.RunExclusiveAsync(async () =>
        {
            var sessions = await dbContext.Sessions
                .Where(session => !TerminalStatuses.Contains(session.Status))
                .ToArrayAsync(cancellationToken);
            var now = timeProvider.GetUtcNow();
            var recoveredCount = 0;

            foreach (var session in sessions)
            {
                var status = FocusSessionStatusTransitions.Parse(session.Status);
                switch (status)
                {
                    case FocusSessionState.Starting:
                        await mutationService.RestoreAsync(
                            session.Id,
                            FocusSessionFinalStatus.Failed,
                            cancellationToken);
                        recoveredCount++;
                        break;
                    case FocusSessionState.Active when session.EndsAt <= now:
                        await mutationService.RestoreAsync(
                            session.Id,
                            FocusSessionFinalStatus.Completed,
                            cancellationToken,
                            endReason: "timer");
                        recoveredCount++;
                        break;
                    case FocusSessionState.Active:
                        break;
                    case FocusSessionState.Restoring:
                        var finalStatus = session.EndReason switch
                        {
                            "timer" => FocusSessionFinalStatus.Completed,
                            "user" => FocusSessionFinalStatus.Cancelled,
                            null => FocusSessionFinalStatus.Failed,
                            _ => throw new InvalidDataException(
                                $"Unknown focus session end reason '{session.EndReason}'.")
                        };
                        await mutationService.RestoreAsync(
                            session.Id,
                            finalStatus,
                            cancellationToken);
                        recoveredCount++;
                        break;
                    default:
                        throw new InvalidDataException(
                            $"Unexpected focus session status '{session.Status}'.");
                }
            }

            return recoveredCount;
        }, cancellationToken);
}

public sealed class FocusSessionRecoveryWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<FocusSessionRecoveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var retryAttempt = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var recoveryService = scope.ServiceProvider
                    .GetRequiredService<FocusSessionRecoveryService>();
                await recoveryService.RecoverAsync(stoppingToken);
                retryAttempt = 0;
                await Task.Delay(TimeSpan.FromSeconds(1), timeProvider, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                retryAttempt++;
                var delaySeconds = Math.Min(
                    5 * Math.Pow(2, Math.Min(retryAttempt - 1, 16)),
                    300);
                var retryDelay = TimeSpan.FromSeconds(delaySeconds);
                logger.LogError(
                    exception,
                    "Focus session recovery failed; retrying in {RetryDelay}.",
                    retryDelay);

                try
                {
                    await Task.Delay(retryDelay, timeProvider, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
            }
        }
    }
}
