using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NetForge.Server.Data;
using NetForge.Server.Platform.MultiTenancy;

namespace NetForge.Tests.Integration.Fixtures;

/// <summary>
/// A throwaway database for one test fixture: created on first use, dropped on dispose. SQLite by default,
/// so <c>dotnet test</c> needs nothing installed. Set <c>TEST_DATABASE</c> to run the same suite on the engine
/// you deploy on — the only way to see what SQLite hides (collation, date and decimal storage, what LINQ
/// translates):
/// <list type="bullet">
/// <item><c>TEST_DATABASE=sqlserver</c> — LocalDB, unless <c>TEST_DATABASE_SERVER</c> holds a connection
/// string for another server.</item>
/// <item><c>TEST_DATABASE=postgres</c> — <c>TEST_DATABASE_SERVER</c> must hold a connection string for the
/// server (e.g. <c>Host=localhost;Username=postgres;Password=…</c>; its Database is ignored).</item>
/// </list>
/// Each instance makes its own <c>test_…</c> database, so fixtures never share state. On the provider this
/// project ships migrations for, the web factory boots through them, so a run also proves they apply.
/// </summary>
public sealed class TestDatabase : IDisposable
{
    public const string ProviderVariable = "TEST_DATABASE";
    public const string ServerVariable = "TEST_DATABASE_SERVER";

    /// <summary>The <c>Database:Provider</c> value the suite runs on: sqlite, sqlserver or postgres.</summary>
    public static string Provider { get; } = (Environment.GetEnvironmentVariable(ProviderVariable) ?? "").Trim().ToLowerInvariant() switch
    {
        "" or "sqlite" => "sqlite",
        "sqlserver" or "mssql" => "sqlserver",
        "postgres" or "postgresql" => "postgres",
        var other => throw new InvalidOperationException($"{ProviderVariable}='{other}' isn't a provider: use sqlite, sqlserver or postgres."),
    };

    private readonly string _name = $"test_{Guid.NewGuid():N}";

    public TestDatabase() => ConnectionString = Provider switch
    {
        "sqlite" => $"Data Source={SqlitePath}",
        _ => throw new InvalidOperationException($"{ProviderVariable}={Provider}, but this project wasn't scaffolded for {Provider}."),
    };

    public string ConnectionString { get; }

    private string SqlitePath => Path.Combine(Path.GetTempPath(), $"netforge-{_name}.db");

    /// <summary>Options for an <see cref="AppDbContext"/> built outside the web host — for platform behaviour
    /// no endpoint isolates. Its schema comes from <c>EnsureCreated</c>.</summary>
    public DbContextOptions<AppDbContext> Options(Func<ExecutionStrategyDependencies, IExecutionStrategy>? executionStrategy = null)
    {
        var builder = new DbContextOptionsBuilder<AppDbContext>();
        switch (Provider)
        {
            default:
                builder.UseSqlite(ConnectionString, o => { if (executionStrategy is not null) o.ExecutionStrategy(executionStrategy); });
                break;
        }
        return builder.Options;
    }

    // DROP DATABASE can't take its name as a parameter, and the name is always this fixture's generated test_<guid>.
#pragma warning disable DAP241
    public void Dispose()
    {
        try
        {
            switch (Provider)
            {
                default:
                    SqliteConnection.ClearAllPools();
                    File.Delete(SqlitePath);
                    break;
            }
        }
        catch (Exception)
        {
            // Best effort: a leftover test_… database is harmless, and its name says where it came from.
        }
    }
#pragma warning restore DAP241

    private static string Server(string? fallback) =>
        Environment.GetEnvironmentVariable(ServerVariable) is { Length: > 0 } server ? server
        : fallback ?? throw new InvalidOperationException(
            $"{ProviderVariable}={Provider} needs {ServerVariable}: a connection string for the database server.");
}

/// <summary>An <see cref="ITenantContext"/> pinned to one tenant, for a context built outside a request.</summary>
public sealed class FixedTenant(string tenantId) : ITenantContext
{
    public string TenantId { get; set; } = tenantId;

    public bool IsMultiTenant => true;
}
