# Recipes

Step by step, with code to copy. The short version is in [../CLAUDE.md](../CLAUDE.md), and the conventions are on one screen in [CONVENTIONS.md](CONVENTIONS.md).

**The rule for almost all of them:** copy `_Template/` on the server and `_template/` in the client. That code is the shape everything else has, so don't start from memory.

The examples add projects to the app: a `Project` entity, its API at `/api/projects`, and a screen at `/projects`.

---

## Add a backend feature (vertical slice)

A slice is six files under `Features/{Domain}/`. Start by copying the template:

```bash
cp -r NetForge.Server/Features/_Template NetForge.Server/Features/Projects
```

Then replace these names in the copied files, in this order: `_Template` → `Projects`, `TemplateItem` → `Project`, `Template` → `Project`, `template` → `projects`. That's a working slice. Here's what each file is for, in short:

**`Models.cs`** — entity + DTO + request records:

```csharp
namespace NetForge.Server.Features.Projects;

public class Project
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public record ProjectDto(int Id, string Name, string? Description, DateTimeOffset CreatedAt);
public record CreateProjectRequest(string Name, string? Description);
public record UpdateProjectRequest(string Name, string? Description);
```

**`Permissions.cs`** — one constant per action (`[Description]` feeds the admin catalog UI):

```csharp
using System.ComponentModel;
namespace NetForge.Server.Features.Projects;

public static class ProjectPermissions
{
    [Description("View projects")]    public const string Read   = "projects.read";
    [Description("Create projects")]  public const string Create = "projects.create";
    [Description("Edit projects")]    public const string Update = "projects.update";
    [Description("Delete projects")]  public const string Delete = "projects.delete";
}
```

**`Validators.cs`** — `internal sealed` validator per request (the `ValidationFilter` runs them automatically):

```csharp
using FluentValidation;
namespace NetForge.Server.Features.Projects;

internal sealed class CreateProjectValidator : AbstractValidator<CreateProjectRequest>
{
    public CreateProjectValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).MaximumLength(1000);
    }
}
```

**`Mappings.cs`** — static extension, no AutoMapper:

```csharp
namespace NetForge.Server.Features.Projects;

internal static class ProjectMappings
{
    public static ProjectDto ToDto(this Project e) => new(e.Id, e.Name, e.Description, e.CreatedAt);
}
```

**`EfConfig.cs`** — `IEntityTypeConfiguration<T>`:

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace NetForge.Server.Features.Projects;

internal sealed class ProjectConfig : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> b)
    {
        b.ToTable("Projects");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Description).HasMaxLength(1000);
    }
}
```

**`Endpoints.cs`** — the `IFeatureEndpoints` impl. Note the filter placement: validation/performance per group, **transaction per write handler**:

```csharp
using Microsoft.EntityFrameworkCore;
using NetForge.Server.Data;
using NetForge.Server.Platform.Authorization;
using NetForge.Server.Platform.Errors;
using NetForge.Server.Platform.Features;
using NetForge.Server.Platform.Filters;

namespace NetForge.Server.Features.Projects;

public sealed class ProjectEndpoints : IFeatureEndpoints
{
    public void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/projects")
            .WithTags("Projects")
            .AddEndpointFilter<ValidationFilter>()
            .AddEndpointFilter<PerformanceFilter>();

        group.MapGet("/", List).RequirePermission(ProjectPermissions.Read);
        group.MapGet("/{id:int}", Get).RequirePermission(ProjectPermissions.Read);
        group.MapPost("/", Create).RequirePermission(ProjectPermissions.Create).AddEndpointFilter<TransactionFilter>();
        group.MapPut("/{id:int}", Update).RequirePermission(ProjectPermissions.Update).AddEndpointFilter<TransactionFilter>();
        group.MapDelete("/{id:int}", Delete).RequirePermission(ProjectPermissions.Delete).AddEndpointFilter<TransactionFilter>();
    }

    private static async Task<IResult> Get(int id, AppDbContext db, CancellationToken ct) =>
        await db.Set<Project>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) is { } p
            ? Results.Ok(p.ToDto())
            : throw new NotFoundException(nameof(Project), id);   // → 404 ProblemDetails
    // ...List/Create/Update/Delete as in _Template
}
```

Finally, add the migration:

```bash
dotnet ef migrations add AddProjects --project NetForge.Server   # needs the tool: dotnet tool install --global dotnet-ef --version "10.*"
```

The slice is now live — **you never touched `Program.cs`.** `MapAllFeatures()` found it by reflection. Assign the new permissions to a role at `/admin/roles`. The client's side is in *Add a screen*.

> Ordering: if a slice must register before/after others, add `[FeatureOrder(n)]` to the endpoints class (default 100).

---

## Add a screen

Pages are files under `src/pages/`, and their folders are the address. Copy the template:

```bash
cp -r netforge.client/src/pages/_template "netforge.client/src/pages/(app)/projects"
```

A screen folder holds:

- **`index.tsx`** — the screen, default export. Optional same-file `Pending` (loading) and `Catch` (error) exports.
- **`meta.ts`** — `{ title, permissions }`. `permissions` is a note for readers; nothing checks it. Gate the page with `usePermission(…)`, and give its entry in `src/components/app/nav-config.ts` the same permission.
- **`_layout.tsx`** — optional; wraps everything below it.

```ts
// src/pages/(app)/projects/meta.ts
export const meta = {
  title: 'Projects',
  permissions: ['projects.read'] as string[],
};
```

```tsx
// src/pages/(app)/projects/index.tsx
import type { ColumnDef } from '@tanstack/react-table';
import { DataGrid, useDataGrid, DateCell } from '@/components/data-grid';
import { PageHeader } from '@/components/data-states';
import type { ProjectDto } from '@/lib/api/projects'; // written by hand, see below
import { useDocumentTitle } from '@/hooks/use-document-title';
import { meta } from './meta';

export default function ProjectsPage() {
  useDocumentTitle(meta.title);
  const grid = useDataGrid<ProjectDto>({ endpoint: '/projects', defaultSort: { id: 'createdAt', desc: true } });

  const columns: ColumnDef<ProjectDto>[] = [
    { id: 'name', accessorKey: 'name', header: 'Name', meta: { label: 'Name' } },
    {
      id: 'createdAt',
      header: 'Created',
      meta: { label: 'Created' },
      cell: ({ row }) => <DateCell value={row.original.createdAt} />,
    },
  ];

  return (
    <>
      <PageHeader title="Projects" />
      <DataGrid grid={grid} columns={columns} getRowId={(p) => String(p.id)} />
    </>
  );
}
```

> Columns are TanStack Table `ColumnDef<T>` — `id`/`accessorKey` for the field, `header` for the label, `cell` for custom rendering (reuse `DateCell`/`BadgeCell` from the same barrel), `meta.label` for the column-visibility menu. A column with no `accessorKey` should set `enableSorting: false`. `DataGrid` + `useDataGrid` come from the `@/components/data-grid` barrel; `PageHeader`/`EmptyState`/`ErrorState`/`LoadingSkeleton` from `@/components/data-states`.

> `(app)` and `(auth)` are **route groups** — parentheses organize files without adding a URL segment. `_`-prefixed files/dirs are ignored by the router (same convention as the backend `_Template`).

**The typed API client is hand-authored, not generated.** Add `src/lib/api/projects.ts` like the modules that are there — declare the DTO interfaces and export a `projectsApi` object wrapping the shared fetch client:

```ts
// src/lib/api/projects.ts
import { api } from './client';

export interface ProjectDto { id: number; name: string; description: string | null; createdAt: string; }
export interface CreateProjectRequest { name: string; description?: string | null; }

export const projectsApi = {
  get: (id: number) => api.get<ProjectDto>(`/projects/${id}`),
  create: (body: CreateProjectRequest) => api.post<ProjectDto>('/projects', body),
};
```

The list of routes does make itself, while `npm run dev` runs.


**It's finished when the six points of [CONVENTIONS.md](CONVENTIONS.md) are true:** loading, empty and error states, a phone, dark mode, the keyboard. The data grid brings most of them. Look at each.

---

## Add a permission

1. A constant in the slice's `Permissions.cs`.
2. `.RequirePermission("projects.archive")` on the endpoint.
3. Assign to a role at `/admin/roles`.

Wildcards work: a role granted `projects.*` satisfies every `projects.x`. The permission auto-appears in the admin catalog because any `*Permissions` class is reflection-discovered.

**Platform-wide permissions.** If the permission acts on the whole app rather than on one tenant's data — accounts, role definitions, app-scoped settings, infrastructure — mark it `[HostPermission]` (on the constant, or on the class for all of them):

```csharp
[HostPermission] // users are the platform's accounts, not one tenant's
public static class UserPermissions { ... }
```

With multi-tenancy on, a host permission applies only in the default tenant, where host admins work. In any other tenant it's dropped from the principal, and `*` or `group.*` grants only the tenant-level permissions they cover, so a customer tenant's Admin administers that tenant and nothing else. Single-tenant apps never see the difference. Leave it off a permission over `ITenantScoped` data, which is nearly every slice.

---

## Build a list, from the query to the screen

The backend speaks **operator-suffix query syntax** and returns `PagedResult<T>`; the client builds that query string and draws the table.

**Backend** — declare a `QuerySpec<T>` allowlist (only listed fields are filterable/sortable/searchable — clients can't probe arbitrary columns), then `ToPagedResultAsync`:

```csharp
// A per-endpoint allowlist. .Allow() = filterable AND sortable; .FilterOnly() / .Searchable() / .DefaultSort() refine.
private static QuerySpec<Project> Spec() => new QuerySpec<Project>()
    .Allow("name", p => p.Name)
    .Allow("createdAt", p => p.CreatedAt)
    .Searchable(p => p.Name)
    .Searchable(p => p.Description)
    .DefaultSort("createdAt", descending: true);   // stable order when the request specifies none

private static async Task<IResult> List(PagedRequest request, AppDbContext db, CancellationToken ct)
{
    var paged = await db.Set<Project>().AsNoTracking()
        .ToPagedResultAsync(request, Spec(), p => p.ToDto(), ct);   // CountAsync + Skip/Take + map
    return Results.Ok(paged);
}
```

That endpoint now answers `GET /api/projects?page=1&pageSize=20&name=contains:foo&createdAt=gte:2026-01-01&sort=name:asc`. Supported operators: `eq` `ne` `gt` `gte` `lt` `lte` `contains` `startswith` `endswith` `in:a,b` `nin:a,b` `null` `notnull`. `sort=field:asc|desc` (comma-separated for multi-sort). `search=` runs across the `.Searchable(...)` fields. Unknown fields and unparseable operands are silently skipped rather than 500-ing.

**Client** — `useDataGrid({ endpoint })` keeps the page, sort, search and filters, and fetches with TanStack Query. `<DataGrid>` draws the rows, and keeps the selection and the visible columns. The code is in *Add a screen*.

> On SQLite, dates sort and filter because `SqliteValueConverters` stores a `DateTimeOffset` as ticks, and money because it's stored as whole cents.

---

## Report an error

**Never `throw new Exception(...)`.** Throw a `DomainException` subclass; the global handler renders RFC 7807 ProblemDetails with `status`, `title`, `detail`, `code`, and `traceId`:

```csharp
throw new NotFoundException(nameof(Project), id);          // 404  NOT_FOUND
throw new BadRequestException("Start date must precede end date."); // 400 BAD_REQUEST
throw new ConflictException();                             // 409  CONFLICT
throw new ForbiddenException();                            // 403  FORBIDDEN
throw new UnauthorizedException("Bad code", "INVALID_2FA"); // 401 with a typed code
throw new ValidationException(new Dictionary<string, string[]>
{
    ["email"] = ["Already in use."],
});                                                        // 400  VALIDATION_FAILED + field errors
```

`<ErrorState>` shows the message, with the `traceId` in a part that folds out. `useSubmitForm` puts field errors beside their fields.

---

## Add a setting

Register a definition (anywhere that runs at startup — typically a slice's `ISettingsContributor`):

```csharp
SettingDefinitions.Register(
    key: "Projects.DefaultColor",
    type: typeof(string),
    scopes: [SettingScope.App, SettingScope.Tenant],
    defaultValue: "#6366f1",
    category: "Projects");
```

Read it anywhere via the injected `ISettingService`:

```csharp
var color = await _settings.GetAsync<string>("Projects.DefaultColor");
```

The settings page at `/admin/settings` shows every setting that has the `App` scope: no UI code to write. It saves **App** values only. For a value per tenant or per user, save it from your own endpoint and name whose it is, or nobody ever reads it:

```csharp
await _settings.SetAsync("Projects.DefaultColor", "#0ea5e9", SettingScope.Tenant, tenant.TenantId, ct);
```

Reading needs nothing extra: `GetAsync` looks for the user's value, then the tenant's, then the app's, then the default.

---

## Soft delete + restore

Add the `ISoftDeletable` marker to the entity:

```csharp
public class Project : ISoftDeletable
{
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    // ...
}
```

A global `!IsDeleted` query filter is applied automatically. To reach deleted rows (e.g. a "Deleted" facet or a restore endpoint), switch off that filter by name:

```csharp
var deleted = await db.Set<Project>().IgnoreQueryFilters([QueryFilters.SoftDelete])
    .Where(p => p.IsDeleted).ToListAsync(ct);
```

> ⚠️ An entity can be both `ISoftDeletable` and `ITenantScoped`: the filters are named, so each works on its own. That's why a bare `IgnoreQueryFilters()` is dangerous here — it drops the tenant filter too, and returns every tenant's rows.

---

## Optimistic concurrency

Give the entity a `Guid RowVersion` concurrency token:

```csharp
public Guid RowVersion { get; set; }
// EfConfig:
b.Property(x => x.RowVersion).IsConcurrencyToken();
```

On update, set the original value from the client's token and translate the EF exception to a 409:

```csharp
db.Entry(item).Property(x => x.RowVersion).OriginalValue = req.RowVersion;
item.RowVersion = Guid.NewGuid();
try { await db.SaveChangesAsync(ct); }
catch (DbUpdateConcurrencyException) { throw new ConflictException("This record changed since you loaded it."); }
```

---

## Tenant-scope an entity

Add the `ITenantScoped` marker:

```csharp
public class Project : ITenantScoped
{
    public string TenantId { get; set; } = default!;
    // ...
}
```

A global `WHERE TenantId = current` filter applies automatically; the tenant comes from `ITenantContext`, resolved per request by `TenantResolutionMiddleware`.

Read the active tenant in a handler with `ITenantContext.TenantId` (returns the seeded `"default"` constant in single-tenant mode and outside a request — jobs/seeders). For per-tenant role assignment use `ITenantRoleService` (**never** write `AspNetUserRoles` directly — the claims factory only reads `TenantUserRole`).

---

## Store money

Use `decimal` and say how many digits it can have:

```csharp
// EfConfig
b.Property(x => x.Price).HasPrecision(18, 2);
```

PostgreSQL and SQL Server use the precision for the column. On SQLite, `AppDbContext` stores every `decimal` as INTEGER cents by itself, so values sort, compare and `Sum` correctly there and keep two decimals. Don't calculate inside a query (`p.Price * 2` works on the cents): load the values first.

---

## Add comments and history to a record

Put the discussion on the page that shows the record:

```tsx
import { Comments } from '@/components/comments/comments';

<Comments entityType="Project" entityId={String(project.id)} />
```

Each has its own loading, empty and error states. People delete their own comments, and whoever has `comments.moderate` deletes any.

**Declare the record as a comment target** — a thread is exactly as private as its record, so the comments API refuses any type no slice has declared. One line per record type, in the slice (reflection-discovered):

```csharp
internal sealed class ProjectCommentTargets : ICommentTargetProvider
{
    public IEnumerable<CommentTarget> Targets =>
    [
        new("Project", ProjectPermissions.Read, (db, id, ct) => int.TryParse(id, out var key)
            ? db.Set<Project>().AnyAsync(p => p.Id == key, ct)   // under the tenant filter
            : Task.FromResult(false)),
    ];
}
```

Reading, posting, and the `@mention` people lookup then all need `projects.read`, the record must exist in the caller's tenant, and the people offered to mention are that tenant's members.

---

## Add a language

1. Copy `src/locales/en.json` to `src/locales/it.json` and translate the values.
2. In `src/i18n.config.ts`, import the file into `resources` and add `{ code: 'it', name: 'Italiano', dir: 'ltr' }` to `LANGUAGES`. The name is what the language calls itself.

`dir: 'rtl'` turns the whole layout around, as long as styles use `ms-/me-/ps-/pe-` and never `ml-/mr-/pl-/pr-`.

---

## Add a health check

Implement `IHealthCheck`, then register it in `Platform/Health/HealthSetup.cs`:

```csharp
services.AddHealthChecks()
    .AddCheck<ProjectQueueHealthCheck>("project-queue", tags: [HealthSetup.Ready]);
```

A check tagged `ready` counts for `/health/ready`, and gets a card on `/admin/health`. `/health/live` only says that the app runs, for a host that restarts it when it doesn't.

---

## Rate-limit or version a slice

**Rate limit** — the whole `/api/*` surface already has a generous global sliding window. Add the strict per-IP credential throttle to a group:

```csharp
group.RequireRateLimiting(RateLimitSetup.Auth);   // 10/min per IP — for credential endpoints
group.RequireRateLimiting(RateLimitSetup.Api);    // opt-in per-caller window for an expensive group
```

Define a new named policy in `RateLimitSetup` for a different shape — rejections already render as RFC 7807 ProblemDetails (`RATE_LIMITED` + `Retry-After`).

**Version** — the surface is unversioned-but-ready (default v1.0, `AssumeDefaultVersionWhenUnspecified`). Opt a group in explicitly:

```csharp
app.NewVersionedApi("Projects").MapGroup("/api/projects").HasApiVersion(ApiVersioningSetup.V1);
```

---

## Test a slice

Copy the `_Template` test folders (they mirror the slice copy recipe):

**Unit** (`tests/Tests.Unit/Features/_Template/`) — pure validators + mappers. Runs as it is; rename as in the slice:

```csharp
[Fact]
public void Validator_requires_a_name()
{
    var v = new CreateProjectValidator();
    v.Validate(new CreateProjectRequest("Widget", null)).IsValid.ShouldBeTrue();
    v.Validate(new CreateProjectRequest("", null)).IsValid.ShouldBeFalse();
}
```

**Integration** (`tests/Tests.Integration/Features/_Template/`) — a `Skip`ped `WebApplicationFactory` endpoint test. Rename as in the slice, and **delete the `Skip`**:

```csharp
[Collection(IntegrationCollection.Name)]
public sealed class ProjectsCrudTests(CustomWebApplicationFactory factory)
{
    [Fact]
    public async Task Create_then_get_round_trips()
    {
        var client = factory.CreateAuthenticatedClient(permissions: [ProjectPermissions.Read, ProjectPermissions.Create]);
        var create = await client.PostAsJsonAsync("/api/projects", new CreateProjectRequest("From a test", null));
        create.StatusCode.ShouldBe(HttpStatusCode.Created);
    }
}
```

Stack: **xUnit v3 + Shouldly + NSubstitute**. Integration tests share a `CustomWebApplicationFactory` (a temporary SQLite file, and a `TestAuthHandler` that signs in whoever the test names) over a collection fixture. `factory.CreateAuthenticatedClient(permissions: […])` mints exactly the permission claims a scenario needs.

> The `_Template` integration test is `Skip`ped *by design* — `_Template` is unregistered scaffolding (no route, no table), so the call would 404. It's a copy-source starting point, not a temporary skip.

---

## Model an organisation: units in a tree

Departments inside faculties inside colleges, regions inside divisions, cost centres, branches: any "units
inside units" structure whose depth differs from one customer to the next. This project has none, since
most apps never need it, but it is easy to get quietly wrong. Build it this way: one self-referencing,
tenant-scoped entity whose ancestry is a **materialised path**, and one service that is the only code allowed
to change it.

**The entity** (copy `_Template`, then):

```csharp
public sealed class OrgUnit : ITenantScoped
{
    public Guid Id { get; set; }                // assigned in code: it is part of Path
    public string TenantId { get; set; } = string.Empty;
    public required string Name { get; set; }
    public string? Kind { get; set; }           // "Department", "Region": a label, not a depth
    public Guid? ParentId { get; set; }
    public OrgUnit? Parent { get; set; }
    public string Path { get; set; } = "";      // "/{rootId:N}/{childId:N}/", slash-TERMINATED
    public int Depth { get; set; }              // 0 at a root; stored, not counted
    public bool IsActive { get; set; } = true;  // retired, never deleted
}

// EfConfig.cs
builder.Property(x => x.Id).ValueGeneratedNever();
builder.Property(x => x.Path).HasMaxLength(400).IsRequired(); // indexable: SQL Server caps a key at 1,700 bytes
builder.HasOne(x => x.Parent).WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
builder.HasIndex(x => new { x.TenantId, x.Path });           // every rollup is a range scan on this
```

**The service** owns `Path` and `Depth`: create, rename, move, retire, and nothing else writes them.

```csharp
public sealed class OrgUnitTree(AppDbContext db, IAuditService audit)
{
    public const int MaxDepth = 10;

    public IQueryable<OrgUnit> Subtree(string path) => db.Set<OrgUnit>().Where(u => u.Path.StartsWith(path));

    private static string PathFor(OrgUnit? parent, Guid id) => $"{parent?.Path ?? "/"}{id:N}/";

    public async Task MoveAsync(Guid unitId, Guid? newParentId, CancellationToken ct)
    {
        var unit = await RequireAsync(unitId, ct);
        var parent = newParentId is { } id ? await RequireAsync(id, ct) : null;

        // A prefix test, not a parent-chain walk: it stays right when the tree is already corrupt.
        if (parent is not null && parent.Path.StartsWith(unit.Path, StringComparison.Ordinal))
            throw new BadRequestException($"“{parent.Name}” sits inside “{unit.Name}”. Move that unit out first.");

        var oldPath = unit.Path;
        var newPath = PathFor(parent, unit.Id);
        var depthShift = (parent is null ? 0 : parent.Depth + 1) - unit.Depth;
        if (await Subtree(oldPath).MaxAsync(u => u.Depth, ct) + depthShift >= MaxDepth)
            throw new BadRequestException($"That move would push part of “{unit.Name}” past {MaxDepth} levels.");

        // One statement for the unit and its whole subtree, parent link included, so they never disagree.
        await Subtree(oldPath).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.ParentId, u => u.Id == unitId ? newParentId : u.ParentId)
            .SetProperty(u => u.Path, u => newPath + u.Path.Substring(oldPath.Length))
            .SetProperty(u => u.Depth, u => u.Depth + depthShift), ct);

        // ExecuteUpdate bypasses the change tracker, so the audit interceptor never sees it.
        await audit.LogAsync("OrgUnits", "Moved", nameof(OrgUnit), unit.Id.ToString(), new { to = newParentId }, ct);
    }

    // CreateAsync: Id = Guid.CreateVersion7(), Path = PathFor(parent, Id), Depth = parent.Depth + 1.
    // RetireAsync: refuse while an active child (or anything your domain assigns to units) sits under it.
}
```

A rollup is then one indexed query, whatever the depth:

```csharp
var unitIds = tree.Subtree(unit.Path).Where(u => u.IsActive).Select(u => u.Id);
var headcount = await db.Set<Staff>().CountAsync(s => unitIds.Contains(s.OrgUnitId), ct);
```

Each rule below, broken, gives a quietly wrong number rather than an exception:

- **The trailing slash is load-bearing.** Without it `/1` is a prefix of `/14`, and a rollup absorbs a sibling.
- **The path holds ids, not names**, so a rename touches one row. The id is in the path, so it is assigned
  before the row is saved.
- **Bound the depth.** It keeps `Path` indexable and is the cheap half of cycle prevention.
- **Retire, don't delete**, so last year's numbers stay true.
- **Sibling names are unique among active units, ignoring case**, checked in the service: a filtered unique
  index is provider-specific, and providers disagree on whether NULL parents (roots) collide.
- Run the tests on your production engine too (`TEST_DATABASE=sqlserver|postgres`): a `Substring` inside
  `ExecuteUpdate` is exactly where providers differ.

## Give the app's tables their own schema

*On PostgreSQL and SQL Server.* Tables sit in the default schema (`dbo` / `public`), which is what every tool, tutorial
and hand-written query expects. When a DBA wants the app in a schema of its own (one `GRANT … ON SCHEMA` for a
reporting login, or a database shared with other systems), it is one line plus a migration:

```csharp
// AppDbContext.OnModelCreating, right after base.OnModelCreating(builder). SQLite has no schemas.
if (!Database.IsSqlite())
    builder.HasDefaultSchema("app");
```

```bash
dotnet ef migrations add MoveToAppSchema   # EnsureSchema + a move per table; data is kept
```

- **Raw SQL now needs the prefix** on the server engines (`app.Projects`) but must not have it on SQLite. A
  statement written against the SQLite dev database passes there and fails in production, so build the name
  from the model, delimited for whichever provider is running:

  ```csharp
  var projects = db.Model.FindEntityType(typeof(Project))!;
  var table = db.GetService<ISqlGenerationHelper>()
      .DelimitIdentifier(projects.GetTableName()!, projects.GetSchema()); // [app].[Projects] · "app"."Projects" · "Projects"
  ```
- `HasDefaultSchema` leaves EF's `__EFMigrationsHistory` where it is. That's fine: it's bookkeeping, not app
  data. Moving it too (`.MigrationsHistoryTable("__EFMigrationsHistory", "app")` on the provider in
  `Program.cs`) is only safe on a database that has no history yet; on an existing one, move the table by hand
  first, or EF won't find it and will try to re-run every migration.
