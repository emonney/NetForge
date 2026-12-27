using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using NetForge.Server.Data;
using NetForge.Server.Data.Migrations;

namespace NetForge.Server.Platform.Health;

/// <summary>Reachability of the application database plus whether any EF migration is still pending.</summary>
public sealed class DatabaseHealthCheck(AppDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        if (!await db.Database.CanConnectAsync(ct))
            return HealthCheckResult.Unhealthy("Cannot connect to the application database.");

        // On any other provider the schema was built from the model (see DatabaseSeeder), so none of them is waiting.
        var migrates = db.Database.ProviderName == ShippedMigrations.ProviderName;
        var pending = migrates ? (await db.Database.GetPendingMigrationsAsync(ct)).Count() : 0;
        var data = new Dictionary<string, object>
        {
            ["provider"] = db.Database.ProviderName ?? "unknown",
            ["pendingMigrations"] = pending,
        };

        return pending == 0
            ? HealthCheckResult.Healthy(
                migrates ? "Database reachable; schema is up to date." : "Database reachable; schema was built from the model.", data)
            : HealthCheckResult.Degraded($"Database reachable, but {pending} migration(s) pending.", data: data);
    }
}
