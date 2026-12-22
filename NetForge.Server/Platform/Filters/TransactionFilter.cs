using Microsoft.EntityFrameworkCore;
using NetForge.Server.Data;

namespace NetForge.Server.Platform.Filters;

/// <summary>
/// Wraps a write handler in a DB transaction: commit on success, roll back if the handler
/// throws. Apply per write handler (not the group) so reads don't pay the cost. The handler
/// still owns its <c>SaveChangesAsync</c> calls — this only defines the atomic boundary.
/// <para>
/// The transaction runs <b>inside the provider's execution strategy</b>, because a retrying strategy
/// (<c>EnableRetryOnFailure</c>, on by default for the server providers) refuses a transaction opened
/// outside it — and refuses it late, from the handler's first <c>SaveChanges</c>, so every write
/// endpoint 500s with an error that points at the handler instead of here. Without retries the
/// strategy just runs the delegate once.
/// </para>
/// </summary>
public sealed class TransactionFilter(AppDbContext db) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        // Nested apply (already inside a transaction) — just pass through.
        if (db.Database.CurrentTransaction is not null)
            return await next(context);

        var attempt = 0;
        return await db.Database.CreateExecutionStrategy().ExecuteAsync(
            async ct =>
            {
                // A retry re-runs the handler from the top. Whatever the failed attempt left tracked would
                // otherwise be saved again beside what it adds afresh — and an entity it re-loads would come
                // back already modified, so a `stock -= qty` would apply twice.
                if (attempt++ > 0) db.ChangeTracker.Clear();

                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                var result = await next(context); // throws propagate → using disposes → rollback
                await transaction.CommitAsync(ct);
                return result;
            },
            context.HttpContext.RequestAborted);
    }
}
