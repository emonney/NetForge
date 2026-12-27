using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NetForge.Server.Data.Migrations;

namespace NetForge.Server.Data.Seed;

/// <summary>
/// Creates/migrates the schema and seeds the initial data. Shared by app boot (Program.cs) and the demo
/// factory-reset (<see cref="NetForge.Server.Features.Sales.DemoMaintenance"/>) so the two can't drift —
/// a factory reset must reproduce exactly what a fresh boot seeds. The conditional comment guards keep the
/// per-tier seeders (MultiTenant / Demo) out of trimmed scaffolds, exactly as they were in Program.cs.
/// </summary>
public static class DatabaseSeeder
{
    /// <summary>
    /// Runs <paramref name="work"/> under the provider's execution strategy, so that a dropped connection or a server
    /// that is still starting is tried again, and any other error ends it at once. Each attempt has a scope of its own:
    /// what a failed one left tracked would be saved a second time. Nobody is served meanwhile, so no attempt starts
    /// after <paramref name="patience"/>.
    /// </summary>
    /// <exception cref="TimeoutException">The database stayed away; the inner exception is the last attempt's.</exception>
    public static async Task WithRetriesAsync(IServiceProvider services, TimeSpan patience, Func<IServiceProvider, Task> work)
    {
        await using var scope = services.CreateAsyncScope();
        var strategy = scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.CreateExecutionStrategy();
        using var outOfPatience = new CancellationTokenSource(patience);
        Exception? failure = null;
        try
        {
            await strategy.ExecuteAsync(async _ =>
            {
                if (failure is not null)
                    services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DatabaseSeeder)).LogWarning(
                        "The database isn't ready ({Reason}). Trying again.", failure.Message);

                await using var attempt = services.CreateAsyncScope();
                try
                {
                    await work(attempt.ServiceProvider);
                }
                catch (Exception ex)
                {
                    failure = ex;
                    throw;
                }
            }, outOfPatience.Token);
        }
        catch (Exception ex) when (failure is not null
            && (ex is RetryLimitExceededException || ex is OperationCanceledException && outOfPatience.IsCancellationRequested))
        {
            throw new TimeoutException("The database didn't become ready in time.", failure);
        }
    }

    public static async Task SeedAsync(IServiceProvider services, IConfiguration config, IHostEnvironment env)
    {
        var db = services.GetRequiredService<AppDbContext>();

        // The project ships migrations for one provider (its --database). On that provider, migrate: EF refuses
        // to if the model has moved on without a migration, so after a forgotten `dotnet ef migrations add` nothing
        // is applied or seeded, and the app runs on degraded with the error in its log. On any other provider (a
        // dev-split's SQLite dev database, or one switched to by config) there is nothing to migrate with, so build
        // the schema from the model: that works on first run but can never add a column, hence the warning.
        if (db.Database.ProviderName == ShippedMigrations.ProviderName)
            db.Database.Migrate();
        else if (db.Database.EnsureCreated())
        {
            services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DatabaseSeeder)).LogWarning(
                "Created the schema from the model: this project ships no migrations for {Provider}. That schema " +
                "can't evolve — when the model changes, delete this database, or add migrations for this provider.",
                db.Database.ProviderName);
        }

        // Seeding is a machine write, not a user action: without this the trail opens with hundreds of
        // identical rows stamped in the same second, which buries the real history and turns every
        // activity-over-time view into one spike. DemoActivitySeeder writes the trail we actually want.
        using var _ = NetForge.Server.Platform.Auditing.AuditSuppression.Begin();

        await IdentitySeeder.SeedAsync(services);

        // Demo content (the user directory, the Sales sample data, and the activity feeds) is opt-in:
        // always in Development, or anywhere "Seed:DemoData" is true (e.g. the public demo site).
        if (env.IsDevelopment() || config.GetValue<bool>("Seed:DemoData"))
        {
            await DemoUsersSeeder.SeedAsync(services);
            await DemoActivitySeeder.SeedAsync(services);
        }
    }
}
