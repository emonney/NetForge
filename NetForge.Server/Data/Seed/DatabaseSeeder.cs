using Microsoft.EntityFrameworkCore;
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
    public static async Task SeedAsync(IServiceProvider services, IConfiguration config, IHostEnvironment env)
    {
        var db = services.GetRequiredService<AppDbContext>();

        // The project ships migrations for one provider (its --database). On that provider, migrate: EF refuses
        // to if the model has moved on without a migration, so a forgotten `dotnet ef migrations add` stops the
        // boot. On any other (a dev-split's SQLite dev database, or a provider switched by config) there is
        // nothing to migrate with, so build the schema from the model: that works on first run but can never
        // add a column, hence the warning.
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
