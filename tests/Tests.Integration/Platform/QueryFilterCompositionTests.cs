using Microsoft.EntityFrameworkCore;
using NetForge.Server.Data;
using NetForge.Server.Platform.MultiTenancy;
using NetForge.Server.Platform.Persistence;
using NetForge.Tests.Integration.Fixtures;
using Shouldly;

namespace NetForge.Tests.Integration.Platform;

/// <summary>
/// The tenant and soft-delete query filters on an entity that carries both markers. This is where a
/// tenant-isolation leak would hide, so it is proven on a probe entity of its own rather than through a
/// domain slice — the only real entities with both markers live in the optional Sales demo, which a
/// demo-free scaffold doesn't have.
/// </summary>
public sealed class QueryFilterCompositionTests : IDisposable
{
    private readonly TestDatabase _database = new();

    [Fact]
    public async Task Both_filters_apply_together()
    {
        await SeedAsync();
        await using var db = Create("a");

        (await NamesAsync(db.Set<FilterProbe>())).ShouldBe(new[] { "a-live" });
    }

    [Fact]
    public async Task Ignoring_soft_delete_by_name_keeps_tenant_isolation()
    {
        await SeedAsync();
        await using var db = Create("a");

        (await NamesAsync(db.Set<FilterProbe>().IgnoreQueryFilters([QueryFilters.SoftDelete])))
            .ShouldBe(new[] { "a-deleted", "a-live" });
    }

    [Fact]
    public async Task Ignoring_the_tenant_filter_by_name_keeps_soft_delete()
    {
        await SeedAsync();
        await using var db = Create("a");

        (await NamesAsync(db.Set<FilterProbe>().IgnoreQueryFilters([QueryFilters.Tenant])))
            .ShouldBe(new[] { "a-live", "b-live" });
    }

    [Fact]
    public async Task The_tenant_is_read_per_query_not_frozen_into_the_cached_model()
    {
        await SeedAsync();
        await using (var a = Create("a")) (await NamesAsync(a.Set<FilterProbe>())).ShouldBe(new[] { "a-live" });
        await using (var b = Create("b")) (await NamesAsync(b.Set<FilterProbe>())).ShouldBe(new[] { "b-live" });

        var tenant = new FixedTenant("a");
        await using var switching = new ProbeDbContext(Options(), tenant);
        (await NamesAsync(switching.Set<FilterProbe>())).ShouldBe(new[] { "a-live" });
        tenant.TenantId = "b";
        (await NamesAsync(switching.Set<FilterProbe>())).ShouldBe(new[] { "b-live" });
    }

    [Fact]
    public async Task An_anonymous_filter_beside_the_named_ones_is_refused_rather_than_silently_replacing_them()
    {
        // The leak named filters closed: an anonymous HasQueryFilter used to *replace* the tenant filter.
        await using var db = new AnonymousFilterDbContext(Options(), new FixedTenant("a"));

        Should.Throw<InvalidOperationException>(() => db.Model);
    }

    public void Dispose() => _database.Dispose();

    private async Task SeedAsync()
    {
        await using var db = Create("a");
        await db.Database.EnsureCreatedAsync();
        db.AddRange(
            new FilterProbe { TenantId = "a", Name = "a-live" },
            new FilterProbe { TenantId = "a", Name = "a-deleted", IsDeleted = true, DeletedAt = DateTimeOffset.UtcNow },
            new FilterProbe { TenantId = "b", Name = "b-live" },
            new FilterProbe { TenantId = "b", Name = "b-deleted", IsDeleted = true, DeletedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
    }

    private static Task<List<string>> NamesAsync(IQueryable<FilterProbe> query) =>
        query.OrderBy(p => p.Name).Select(p => p.Name).ToListAsync();

    private ProbeDbContext Create(string tenantId) => new(Options(), new FixedTenant(tenantId));

    private DbContextOptions<AppDbContext> Options() => _database.Options();

    public sealed class FilterProbe : ITenantScoped, ISoftDeletable
    {
        public int Id { get; set; }
        public string TenantId { get; set; } = string.Empty;
        public required string Name { get; set; }
        public bool IsDeleted { get; set; }
        public DateTimeOffset? DeletedAt { get; set; }
    }

    // The real AppDbContext model plus the probe. Registered before base.OnModelCreating so the platform's
    // own marker scan is what gives it its filters — nothing here configures one by hand.
    private sealed class ProbeDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant)
        : AppDbContext(options, tenant)
    {
        protected override void OnModelCreating(ModelBuilder builder)
        {
            builder.Entity<FilterProbe>().ToTable("FilterProbes");
            base.OnModelCreating(builder);
        }
    }

    private sealed class AnonymousFilterDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant)
        : AppDbContext(options, tenant)
    {
        protected override void OnModelCreating(ModelBuilder builder)
        {
            builder.Entity<FilterProbe>().ToTable("FilterProbes");
            base.OnModelCreating(builder);
            builder.Entity<FilterProbe>().HasQueryFilter(p => p.Name != "hidden");
        }
    }
}
