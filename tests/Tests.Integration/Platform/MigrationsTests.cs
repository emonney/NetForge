using Microsoft.EntityFrameworkCore;
using NetForge.Server.Data;
using NetForge.Server.Data.Migrations;
using NetForge.Server.Platform.MultiTenancy;
using NetForge.Tests.Integration.Fixtures;
using Shouldly;

namespace NetForge.Tests.Integration.Platform;

/// <summary>
/// The shipped migrations describe the model — so a changed entity without its <c>dotnet ef migrations add</c>
/// fails here, not at the next deploy. Only meaningful on the provider the migrations were generated for;
/// on another (the SQLite default in a server-database project) it skips — run with <c>TEST_DATABASE</c> set.
/// That they also <em>apply</em> to an empty database is proven on every such run: the web factory boots
/// through them and refuses to start with any left pending.
/// </summary>
public sealed class MigrationsTests : IDisposable
{
    private readonly TestDatabase _database = new();

    [Fact]
    public async Task The_shipped_migrations_cover_the_model()
    {
        await using var db = new AppDbContext(_database.Options(), new FixedTenant(TenancyOptions.DefaultTenant));
        Assert.SkipUnless(db.Database.ProviderName == ShippedMigrations.ProviderName,
            $"The migrations are for {ShippedMigrations.ProviderName}; this run is on {db.Database.ProviderName}.");

        db.Database.HasPendingModelChanges().ShouldBeFalse(
            "The model has changes no migration covers: run `dotnet ef migrations add <Name>`.");
    }

    public void Dispose() => _database.Dispose();
}
