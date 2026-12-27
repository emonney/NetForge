using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using NetForge.Server.Data;
using NetForge.Server.Data.Seed;
using NetForge.Server.Platform.MultiTenancy;
using NetForge.Tests.Integration.Fixtures;
using Shouldly;

namespace NetForge.Tests.Integration.Platform;

/// <summary>What the app does at start-up when its database isn't there yet, or goes away halfway. SQLite has no
/// retries of its own, so the test brings a strategy, as <see cref="TransactionFilterTests"/> does.</summary>
public sealed class DatabaseSeederTests : IDisposable
{
    private static readonly TimeSpan Plenty = TimeSpan.FromMinutes(1);

    private readonly TestDatabase _database = new();
    private readonly ServiceProvider _services;

    public DatabaseSeederTests() => _services = new ServiceCollection()
        .AddLogging()
        .AddScoped(_ => new AppDbContext(
            _database.Options(executionStrategy: deps => new RetryOnTransientFailure(deps)), new FixedTenant(TenancyOptions.DefaultTenant)))
        .BuildServiceProvider();

    [Fact]
    public async Task After_a_transient_failure_it_starts_over_with_a_context_of_its_own()
    {
        var contexts = new List<AppDbContext>();

        await DatabaseSeeder.WithRetriesAsync(_services, Plenty, services =>
        {
            contexts.Add(services.GetRequiredService<AppDbContext>());
            return contexts.Count < 3 ? throw new TransientFailure() : Task.CompletedTask;
        });

        contexts.Distinct().Count().ShouldBe(3);
    }

    [Fact]
    public async Task Any_other_error_ends_it_at_once()
    {
        var attempts = 0;

        await Should.ThrowAsync<InvalidOperationException>(() => DatabaseSeeder.WithRetriesAsync(_services, Plenty, _ =>
        {
            attempts++;
            throw new InvalidOperationException("The model has pending changes.");
        }));

        attempts.ShouldBe(1);
    }

    [Fact]
    public async Task When_the_database_stays_away_it_ends_with_the_reason()
    {
        var ended = await Should.ThrowAsync<TimeoutException>(() =>
            DatabaseSeeder.WithRetriesAsync(_services, Plenty, _ => throw new TransientFailure()));

        ended.InnerException.ShouldBeOfType<TransientFailure>();
    }

    [Fact]
    public async Task Out_of_patience_it_does_not_try_again()
    {
        // A busy machine needs a moment before the first attempt begins, and without an attempt there is no reason to report.
        var patience = TimeSpan.FromSeconds(1);
        var attempts = 0;

        var ended = await Should.ThrowAsync<TimeoutException>(() => DatabaseSeeder.WithRetriesAsync(_services, patience, async _ =>
        {
            attempts++;
            await Task.Delay(patience * 1.5, TestContext.Current.CancellationToken);
            throw new TransientFailure();
        }));

        attempts.ShouldBe(1);
        ended.InnerException.ShouldBeOfType<TransientFailure>();
    }

    public void Dispose()
    {
        _services.Dispose();
        _database.Dispose();
    }

    private sealed class TransientFailure : Exception;

    private sealed class RetryOnTransientFailure(ExecutionStrategyDependencies dependencies)
        : ExecutionStrategy(dependencies, maxRetryCount: 5, maxRetryDelay: TimeSpan.FromMilliseconds(1))
    {
        protected override bool ShouldRetryOn(Exception exception) => exception is TransientFailure;
    }
}
