namespace NetForge.Server.Data.Migrations;

/// <summary>
/// The EF provider the migrations beside this file were generated for: the one <c>--database</c> chose.
/// <see cref="Seed.DatabaseSeeder"/> migrates only when that provider is the one running; any other (a
/// dev-split's SQLite dev database, a provider switched by config) gets its schema built from the model
/// instead.
/// </summary>
internal static class ShippedMigrations
{
    public const string ProviderName = "Microsoft.EntityFrameworkCore.Sqlite";
}
