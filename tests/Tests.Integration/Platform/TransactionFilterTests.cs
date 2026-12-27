using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NetForge.Server.Data;
using NetForge.Server.Platform.Filters;
using NetForge.Server.Platform.MultiTenancy;
using NetForge.Tests.Integration.Fixtures;
using Shouldly;

namespace NetForge.Tests.Integration.Platform;

/// <summary>
/// <see cref="TransactionFilter"/> under a <em>retrying</em> execution strategy — what
/// <c>EnableRetryOnFailure</c> installs for the server providers. The test supplies its own strategy (SQLite
/// ships none) to fail on cue; the rule it enforces is provider-independent. A transaction opened outside the
/// strategy made every write endpoint 500 ("does not support user-initiated transactions").
/// </summary>
public sealed class TransactionFilterTests : IDisposable
{
    private readonly TestDatabase _database = new();

    [Fact]
    public async Task A_write_commits_under_a_retrying_execution_strategy()
    {
        await using var db = await CreateAsync();
        var id = NewTenantId();

        await InvokeAsync(db, async () =>
        {
            db.Add(NewTenant(id));
            await db.SaveChangesAsync();
        });

        (await CountAsync(id)).ShouldBe(1);
    }

    [Fact]
    public async Task A_transient_failure_rolls_back_and_reruns_the_handler_on_a_clean_change_tracker()
    {
        await using var db = await CreateAsync();
        var id = NewTenantId();
        var attempts = 0;

        await InvokeAsync(db, async () =>
        {
            // The same work every attempt, as a handler re-run from the top does. Without the tracker reset
            // the second Add collides with the first attempt's still-tracked row.
            db.Add(NewTenant(id));
            await db.SaveChangesAsync();
            if (++attempts == 1) throw new TransientFailure();
        });

        attempts.ShouldBe(2);
        (await CountAsync(id)).ShouldBe(1); // the first attempt's insert was rolled back
    }


    public void Dispose() => _database.Dispose();

    private async Task<AppDbContext> CreateAsync()
    {
        var db = new AppDbContext(
            _database.Options(executionStrategy: deps => new RetryOnTransientFailure(deps)),
            new FixedTenant(TenancyOptions.DefaultTenant));
        await db.Database.EnsureCreatedAsync();
        return db;
    }

    private async Task<int> CountAsync(string id)
    {
        await using var db = new AppDbContext(_database.Options(), new FixedTenant(TenancyOptions.DefaultTenant));
        return await db.Set<Tenant>().CountAsync(t => t.Id == id);
    }

    private static async Task InvokeAsync(AppDbContext db, Func<Task> handler) =>
        await new TransactionFilter(db).InvokeAsync(
            new DefaultEndpointFilterInvocationContext(new DefaultHttpContext()),
            async _ =>
            {
                await handler();
                return Results.Ok();
            });

    private static string NewTenantId() => $"tx-{Guid.NewGuid():N}";

    private static Tenant NewTenant(string id) => new() { Id = id, Name = "Transaction filter probe" };

    private sealed class TransientFailure : Exception;

    private sealed class RetryOnTransientFailure(ExecutionStrategyDependencies dependencies)
        : ExecutionStrategy(dependencies, maxRetryCount: 3, maxRetryDelay: TimeSpan.FromMilliseconds(1))
    {
        protected override bool ShouldRetryOn(Exception exception) => exception is TransientFailure;
    }
}
