using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NetForge.Server.Data;
using NetForge.Server.Platform.MultiTenancy;
using NetForge.Server.Platform.Pagination;
using NetForge.Tests.Integration.Fixtures;
using Shouldly;

namespace NetForge.Tests.Integration.Platform;

/// <summary>Filters, as they arrive in a list's address, all the way to the database.</summary>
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
        var items = await FindAsync(
            new QuerySpec<Chore>().Allow("dueOn", c => c.DueOn), "dueOn", filter,
            new Chore("due") { DueOn = new DateOnly(2026, 12, 24) },
            new Chore("later") { DueOn = new DateOnly(2026, 12, 31) },
            new Chore("never"));

        items.ShouldBe(found);
    }

    [Theory]
    [InlineData("done", "true", "b")]
    [InlineData("done", "gt:false", "a", "b", "c")]
    [InlineData("state", "gte:Paid", "a", "b", "c")]
    [InlineData("state", "lt:Paid", "a", "b", "c")]
    [InlineData("code", "gt:00000000-0000-0000-0000-000000000000", "a", "b", "c")]
    [InlineData("code", "lte:00000000-0000-0000-0000-000000000000", "a", "b", "c")]
    public async Task A_type_without_an_order_ignores_more_and_less(string field, string filter, params string[] found) =>
        (await FindAsync(Kinds, field, filter, Chores)).ShouldBe(found);

    [Theory]
    [InlineData("paid", "b")]
    [InlineData("1", "b")]
    [InlineData("in:Open,Paid", "a", "b")]
    [InlineData("in:Paid,Lost", "b")]
    [InlineData("Paid,Sent", "a", "b", "c")] // together they make Closed, which nobody asked for
    [InlineData("7", "a", "b", "c")]
    public async Task An_enum_is_compared_with_one_of_its_values(string filter, params string[] found) =>
        (await FindAsync(Kinds, "state", filter, Chores)).ShouldBe(found);

    [Theory]
    [InlineData("Home", "b")]
    [InlineData("Home,Urgent", "c")]
    public async Task Flags_can_be_combined(string filter, params string[] found) =>
        (await FindAsync(Kinds, "tags", filter, Chores)).ShouldBe(found);

    public void Dispose() => _database.Dispose();

    private static PagedRequest Where(string field, string filter) => new(Filters: new Dictionary<string, string> { [field] = filter });

    private static QuerySpec<Chore> Kinds => new QuerySpec<Chore>()
        .Allow("done", c => c.Done).Allow("state", c => c.State).Allow("code", c => c.Code).Allow("tags", c => c.Tags);

    private static Chore[] Chores =>
    [
        new("a"),
        new("b") { Done = true, State = ChoreState.Paid, Tags = ChoreTags.Home, Code = Guid.NewGuid() },
        new("c") { State = ChoreState.Closed, Tags = ChoreTags.Home | ChoreTags.Urgent, Code = Guid.NewGuid() },
    ];

    private static async Task<IReadOnlyList<string>> FindAsync(QuerySpec<Chore> spec, string field, string filter, params Chore[] chores)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var db = new TaskContext(new DbContextOptionsBuilder<TaskContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        db.AddRange(chores);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var page = await db.Set<Chore>().ToPagedResultAsync(
            Where(field, filter), spec.Allow("id", c => c.Id).DefaultSort("id"), c => c.Id, TestContext.Current.CancellationToken);
        return page.Items;
    }

    // No entity of the app has all of these types in it, and one of an app built on it may.
    private sealed class TaskContext(DbContextOptions<TaskContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<Chore>();
    }

    private sealed record Chore(string Id)
    {
        public DateOnly? DueOn { get; init; }
        public bool Done { get; init; }
        public ChoreState State { get; init; }
        public ChoreTags Tags { get; init; }
        public Guid Code { get; init; }
    }

    private enum ChoreState { Open = 0, Paid = 1, Sent = 2, Closed = 3 }

    [Flags]
    private enum ChoreTags { None = 0, Home = 1, Urgent = 2 }
}
