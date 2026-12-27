using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NetForge.Server.Data;
using NetForge.Server.Platform.MultiTenancy;
using NetForge.Server.Platform.Pagination;
using NetForge.Tests.Integration.Fixtures;
using Shouldly;

namespace NetForge.Tests.Integration.Platform;

/// <summary>Filters on dates, as they arrive in a list's address, all the way to the database.</summary>
public sealed class ListFilterTests : IDisposable
{
    private readonly TestDatabase _database = new();

    [Theory]
    [InlineData("gte:2026-12-24T08:00:00Z", true)]
    [InlineData("gt:2026-12-24T08:00:00Z", false)]
    [InlineData("gte:2026-12-24T10:00:00+02:00", true)] // the same moment, somewhere else
    [InlineData("gt:2026-12-24T10:00:00+02:00", false)]
    [InlineData("gte:2026-12-24T08:00:00", true)]
    [InlineData("gt:2026-12-24T08:00:00", false)]
    [InlineData("lt:2026-12-25", true)]
    [InlineData("lt:2026-12-24", false)]
    [InlineData("in:2026-12-24T08:00:00,2026-12-31", true)]
    public async Task A_moment_without_an_offset_is_read_as_utc(string filter, bool found)
    {
        await using var db = new AppDbContext(_database.Options(), new FixedTenant(TenancyOptions.DefaultTenant));
        await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        db.Add(new Tenant { Id = "dated", Name = "Dated", CreatedAt = new DateTimeOffset(2026, 12, 24, 8, 0, 0, TimeSpan.Zero) });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var spec = new QuerySpec<Tenant>().Allow("createdAt", t => t.CreatedAt);
        var page = await db.Set<Tenant>().Where(t => t.Id == "dated")
            .ToPagedResultAsync(Where("createdAt", filter), spec, t => t.Id, TestContext.Current.CancellationToken);

        page.TotalItems.ShouldBe(found ? 1 : 0);
    }

    [Theory]
    [InlineData("2026-12-24", "due")]
    [InlineData("ne:2026-12-24", "later", "never")]
    [InlineData("lt:2026-12-31", "due")]
    [InlineData("gte:2026-12-24", "due", "later")]
    [InlineData("in:2026-12-24,2026-12-31", "due", "later")]
    [InlineData("null", "never")]
    [InlineData("soon", "due", "later", "never")] // not a day, so no filter
    public async Task A_day_can_be_compared(string filter, params string[] found)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var db = new TaskContext(new DbContextOptionsBuilder<TaskContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        db.AddRange(new Chore("due", new DateOnly(2026, 12, 24)), new Chore("later", new DateOnly(2026, 12, 31)), new Chore("never", null));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var spec = new QuerySpec<Chore>().Allow("dueOn", c => c.DueOn).Allow("id", c => c.Id).DefaultSort("id");
        var page = await db.Set<Chore>()
            .ToPagedResultAsync(Where("dueOn", filter), spec, c => c.Id, TestContext.Current.CancellationToken);

        page.Items.ShouldBe(found);
    }

    public void Dispose() => _database.Dispose();

    private static PagedRequest Where(string field, string filter) => new(Filters: new Dictionary<string, string> { [field] = filter });

    // No entity of the app has a day in it, and one of an app built on it may.
    private sealed class TaskContext(DbContextOptions<TaskContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<Chore>();
    }

    private sealed record Chore(string Id, DateOnly? DueOn);
}
