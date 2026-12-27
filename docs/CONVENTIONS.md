# NetForge — Conventions Cheat-Sheet

The one-screen reference. For *what to do* see [../CLAUDE.md](../CLAUDE.md); for *how* see [RECIPES.md](RECIPES.md).

**Edition note:** describes every subsystem the template offers; a trimmed/Community scaffold may not include them all. The full online docs — which mark each feature Community or Pro — are at <https://docs.netforge.ebenmonney.com/>.

---

## Naming

| Thing | Convention | Example |
|---|---|---|
| C# types / members | `PascalCase` | `ProductEndpoints`, `ToDto()` |
| C# private fields | `_camelCase` | `_settings`, `_jobs` |
| C# DTOs | `record` | `record ProductDto(int Id, …)` |
| TS vars / functions | `camelCase` | `useDataGrid`, `pagedResult` |
| TS components / types | `PascalCase` | `DataGrid`, `WidgetDefinition` |
| TS file names, components too | `kebab-case` | `use-data-grid.ts`, `data-grid.tsx` |
| Folders (everywhere) | lowercase `kebab-case` | `src/pages/(app)/sales/` |
| Permissions | `feature.action`, lowercase, dotted | `products.read`, `products.*` |
| i18n keys | `feature.subkey.subsubkey` | `sales.products.title` |
| Settings | `Feature.SettingName` | `Sales.DefaultCurrency` |

---

## Backend slice anatomy (`Features/{Domain}/`)

Copy `Features/_Template/` — never hand-roll. Each slice is six files:

| File | Holds |
|---|---|
| `Endpoints.cs` | `IFeatureEndpoints` impl — `MapGroup` + per-action `.RequirePermission(...)` + filters |
| `Models.cs` | entity + DTO `record`s + request `record`s |
| `Validators.cs` | `internal sealed` `AbstractValidator<TRequest>` per request type |
| `Mappings.cs` | `internal static` `ToDto()` extension methods (no AutoMapper) |
| `Permissions.cs` | `static class {Domain}Permissions` — one `const string` per action |
| `EfConfig.cs` | `IEntityTypeConfiguration<T>` |

Auto-registered by reflection (`MapAllFeatures()`). **Never touch `Program.cs`.** Underscore-prefixed (`_Template`) = excluded from registration *and* EF model building.

## Frontend route anatomy (`src/pages/{path}/`)

The path tree **is** the URL tree (generouted; `src/pages` is the required base).

| File | Role |
|---|---|
| `index.tsx` | the screen (default export); optional same-file `Pending` / `Catch` exports = loading / error |
| `_layout.tsx` | wraps a subtree |
| `meta.ts` | `{ title, permissions }` — `permissions` is a note for readers, nothing checks it |
| `(group)/` | organizes without affecting the URL |
| `_anything` | **ignored by the router** (same convention as backend `_Template`) |

Routes regenerate automatically (generouted Vite plugin on `npm run dev`). The typed API client is **hand-authored** per slice at `src/lib/api/{slice}.ts` (interfaces + a `{slice}Api` object over the shared `api` client) — there is no `npm run codegen`.

---

## The three endpoint filters (`MapGroup(...).AddEndpointFilter<X>()`)

| Filter | Does | Apply |
|---|---|---|
| `ValidationFilter` | runs `IValidator<TRequest>` → 400 ProblemDetails | per group |
| `PerformanceFilter` | warns > 500 ms; adds `X-Response-Time` | per group |
| `TransactionFilter` | wraps handler in a DB transaction (inside the execution strategy, so retries are safe) | **per write handler** (reads skip it) |

Auditing is **not** a filter: the EF `AuditInterceptor` records every write automatically. Mark an entity `IAuditExempt` to opt it out; call `IAuditService.LogAsync` for an event that isn't a row change.

---

## The four platform contracts (don't reinvent)

- **Errors** = RFC 7807 ProblemDetails, always. Throw a `DomainException` subclass — **never `throw new Exception(...)`**.
- **Lists** = `PagedRequest` / `PagedResult<T>` + operator-suffix query (`?price=gte:10&status=in:a,b&sort=name:asc`). FE: `<DataGrid>` + `useDataGrid()`.
- **Cross-cutting** = the `IEndpointFilter` pipeline (above), never per-handler wiring.
- **Auth** = cookie (1-min `ValidationInterval`). There is no bearer mode: nothing reads `Auth:Scheme`. If you add tokens, **never** keep one in `localStorage`.

## On the wire

- **Enums cross as strings, never integers.** Put `[JsonConverter(typeof(JsonStringEnumConverter<TEnum>))]` on the enum *declaration* and use the enum itself in DTOs and requests. Both sides stay typed, the JSON carries the member name (`"Department"`), reads are case-insensitive, and an unknown name is a 400 `MALFORMED_REQUEST` naming the field. It's local to that enum — nothing else's payload changes. (Older slices hand-map to a `string`; same wire format, but the request side then has to parse it.)
- **A request the API can't bind** (malformed JSON, an unknown enum name, a wrong-typed route value) is a 400 ProblemDetails with code `MALFORMED_REQUEST` and a traceId — never an empty 400.
- **Anonymous endpoints name their tenant.** An unauthenticated request still resolves a tenant — whatever its host/path/header names, else the default — and the EF filter scopes every query to it. That's right for branding and a leak for anything else. A public endpoint that reads tenant-scoped data takes the tenant explicitly (a route value or the host) and queries with `IgnoreQueryFilters([QueryFilters.Tenant]).Where(x => x.TenantId == tenantId)`, so the requirement is visible in its signature. `AnonymousEndpointsTests` fails on any new anonymous `/api` endpoint until it is reviewed and listed.

---

## Reuse these — don't build your own

| Need | Use |
|---|---|
| A list screen | `useDataGrid({ endpoint })` + `<DataGrid>` (BE returns `PagedResult<T>`; grid state auto-persists to the URL) |
| Multi-select column filter | `<FacetFilter>` from `@/components/data-grid` (emits the `in:` operator) |
| A card/grid view for a list | pass `renderCard={(row) => …}` to `<DataGrid>` (adds a Table⇄Cards toggle, choice saved per `viewKey`) |
| CSV / Excel / PDF export | `TabularExport` — a column returns the value itself, not a string made from it |
| CSV / XLSX import | `TabularImport.ReadRows(stream, fileName)` |
| Make a slice findable in ⌘K | implement `ISearchProvider` (set `Key`, register via `IServiceRegistrar`, scope with `SearchContext.Can(...)`) + a `Search.{Key}` toggle so admins can disable the lane |
| Audit trail | `IAuditService` / the EF audit interceptor; read back with `<AuditTimeline entityType entityId>` |
| Discussion + `@mentions` | `<Comments entityType entityId>` + declare the record as a `CommentTarget` (`ICommentTargetProvider`, with its read permission) — undeclared types have no thread |
| Outgoing webhook event | declare on a `*WebhookEvents` class → `IEventBus.PublishAsync("entity.event", payload)` |
| Background job | `db.AfterCommit(() => _jobs.Enqueue(...))` (one-off, from a write handler) or `[RecurringJob("cron", Id=…)]` on a `static` method |
| DI bindings for a slice | `IServiceRegistrar` (reflection-discovered) |
| Soft delete | add `ISoftDeletable` → global `!IsDeleted` filter; `IgnoreQueryFilters([QueryFilters.SoftDelete])` to reach deleted |
| Tenant scoping | add `ITenantScoped` → global `WHERE TenantId = current`; read via `ITenantContext.TenantId` |
| Per-tenant role assignment | `ITenantRoleService` — **never** write `AspNetUserRoles` directly. When somebody gives it by hand, `GrantGuard.EnsureCanGiveAsync(role, tenantId)` first: nobody gives more than they have |
| Platform-wide permission | `[HostPermission]` on the constant/class → applies only in the default tenant; `*` elsewhere = that tenant's permissions |
| An organisation hierarchy | [RECIPES #23](RECIPES.md#23-model-an-organisation-hierarchy-org-unit-tree): a slash-terminated materialised path, changed only by one service |
| Optimistic concurrency | `Guid RowVersion` `.IsConcurrencyToken()` → catch `DbUpdateConcurrencyException` → `ConflictException` |
| Money | `decimal` + `SqliteValueConverters.DecimalToCents` (stores INTEGER cents so it sorts/filters in SQLite) |
| A setting | `SettingDefinitions.Register("Feature.Key", …)` → `_settings.GetAsync<T>(...)` |
| A dashboard widget | export a `WidgetDefinition` from `src/widgets/widgets/*` → add to `src/widgets/registry.ts` |
| A health check | `.AddCheck<T>("name", tags:[HealthSetup.Ready])` in `Platform/Health/HealthSetup.cs` |
| Strict credential throttle | `.RequireRateLimiting(RateLimitSetup.Auth)`; opt-in per-caller window: `RateLimitSetup.Api` |
| Version a slice | `app.NewVersionedApi("Name").MapGroup(...).HasApiVersion(ApiVersioningSetup.V1)` |

> ✅ `ISoftDeletable` + `ITenantScoped` on one entity: both filters apply, AND-ed — they are **named** filters (EF Core 10). To reach deleted rows keep tenant isolation with `IgnoreQueryFilters([QueryFilters.SoftDelete])`; a bare `IgnoreQueryFilters()` drops both. Never add an *anonymous* `HasQueryFilter` to such an entity — EF throws when one is mixed with named filters.
> ⚠️ Dates on SQLite: `SqliteValueConverters` stores `DateTimeOffset` as ticks, so **comparison, ordering and paging translate on every provider** — filter and sort dates in SQL. What still can't translate on SQLite is date *arithmetic* (truncating to a day, `GROUP BY` date); do that in memory over a bounded window (see the dashboard's day series), never over a whole table.

---

## UI Definition of Done (non-negotiable — six points)

A feature ships only when **all six** are true (else cut the feature, don't lower the bar):

1. **Loading** — skeleton matching content shape (spinners are for in-button submit only).
2. **Empty** — icon + headline + helper sentence + primary action (never bare "No results found.").
3. **Error** — plain language + Retry + traceId in a fold-out (never raw JSON).
4. **Mobile** — verified on a phone viewport (sidebar → drawer, table → cards, ≥ 44 px touch targets).
5. **Dark mode** — parity verified; intentional in both themes.
6. **Keyboard** — tab order, focus rings, Escape closes, Enter submits.

Reuse: `<EmptyState>`, `<ErrorState>`, `<LoadingSkeleton>`, `<PageHeader>`.

---

## Tailwind v4 + dark mode (gotchas)

- Colors live as CSS vars in `:root` / `.dark`, wrapped `hsl(...)`; mapped to utilities via `@theme inline`. No `tailwind.config.ts`.
- `@layer base` references vars **unwrapped** (`var(--background)`, not `hsl(var(--background))`).
- Use semantic tokens (`bg-primary`, `bg-destructive`) — **not** `dark:` variants for theme colors.
- Logical properties only (`ms-`/`me-`/`ps-`/`pe-`) so RTL mirrors automatically.

---

## Commits

```
<type>(<scope>): <imperative summary ~60 chars>

<optional body — WHY, not WHAT>
```

- **Types:** `feat` `fix` `chore` `docs` `refactor` `test` `perf` `ci` `build` `style`.
- Each commit **builds**. One logical change per commit.
- Stage specific files (`git add path`) — **never** `git add .` / `-A`.
- Push only when asked; never force-push without an explicit request.
- Doc drift (CLAUDE.md / this sheet) goes in the **same commit** as the change that caused it.

---

## Don't do this

❌ MediatR/CQRS · ❌ AutoMapper · ❌ `Repository<T>` over EF · ❌ Server Components/SSR · ❌ `useEffect` for fetching · ❌ tokens in `localStorage` · ❌ `throw new Exception(...)` · ❌ `ml-/mr-/pl-/pr-` · ❌ editing `Program.cs` to add a feature · ❌ a new abstraction without 3 real call sites · ❌ comments explaining *what* (only *why*) · ❌ spinner-only loading / "no results found" / raw error JSON · ❌ "I'll fix dark/mobile later" · ❌ a 7th feature while the existing 6 miss the bar.
