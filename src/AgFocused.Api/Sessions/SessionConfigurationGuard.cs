using AgFocused.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace AgFocused.Api.Sessions;

public sealed class SessionConfigurationGuard(
    AgFocusedDbContext dbContext,
    FocusSessionOperationGate operationGate)
{
    public Task<T> RunWhenIdleAsync<T>(
        Func<Task<T>> operation,
        CancellationToken cancellationToken = default) =>
        operationGate.RunExclusiveAsync(async () =>
        {
            if (await dbContext.Sessions.AnyAsync(
                    session => session.ActiveSlot == 1,
                    cancellationToken))
            {
                throw new InvalidOperationException(
                    "Settings and client profiles cannot be changed during a focus session.");
            }

            return await operation();
        }, cancellationToken);
}
