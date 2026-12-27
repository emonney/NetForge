# Project guide

The agent/contributor guide for this app — short by design; read it before making changes. This project was scaffolded from the template documented at <https://docs.netforge.ebenmonney.com/>.

## What this is

An ASP.NET Core 10 + React 19 line-of-business app: a typed minimal-API backend and a file-system-routed
React SPA, with auth, role-based permissions, an admin console, settings, and theming already wired.

## Architecture in 5 bullets

1. **Backend = vertical slices** under `NetForge.Server/Features/{Domain}/` — each slice owns its `Endpoints.cs`,
   `Models.cs`, `Validators.cs`, `EfConfig.cs`, `Mappings.cs`, `Permissions.cs`. Slices self-register via an
   `IFeatureEndpoints` marker — **don't edit `Program.cs` to add a feature.**
2. **Frontend = file-system routes** under `netforge.client/src/pages/{path}/` — the screen is `index.tsx`; `_layout.tsx`
   wraps a subtree; `meta.ts` holds `{ title, permissions }`, which describe the page and protect nothing: check
   the permission in the page. Any `_`-prefixed file/dir is ignored by the router.
3. **Errors = RFC 7807 ProblemDetails, always.** Never `throw new Exception(...)` — throw a `DomainException`
   subclass and the global handler maps it.
4. **Lists = `PagedRequest` / `PagedResult<T>`** with operator-suffix query syntax
   (`?price=gte:10&status=in:a,b&sort=name:asc`).
   On the FE use `useDataGrid()` + `<DataGrid>`.
5. **Cross-cutting concerns = `IEndpointFilter` pipeline** (validation, transaction, performance) —
   applied per slice, not re-implemented per handler. Auditing is not a filter: the EF audit interceptor
   records every write automatically (`IAuditExempt` opts an entity out).

## Add a feature

1. **BE:** copy `NetForge.Server/Features/_Template` → `Features/{Domain}`, rename `Template` → `{Domain}`, then
   `dotnet ef migrations add Add{Domain} --project NetForge.Server`. It auto-registers, and the next boot applies the
   migration. Forget it and the next boot applies **nothing**: the log says "Database initialization (migrate + seed)
   failed" and whatever needs the new table fails. (A dev-split project — SQLite only in
   Development — generates against its server provider: append `-- --Database:Provider sqlserver` or `postgres`.)
2. **FE:** copy `netforge.client/src/pages/_template` → `src/pages/(app)/{domain}`, edit `meta.ts`, add a typed API
   module under `src/lib/api/{domain}.ts` and the sidebar entry in `src/components/app/nav-config.ts`.
3. **Permissions:** add constants in `{Domain}/Permissions.cs`, gate endpoints with `.RequirePermission(...)`,
   assign via `/admin/roles`.

## Extend, don't duplicate

Reuse the platform you were scaffolded with.
Extend the existing nav, settings,
data-grid, auth, and audit instead of building parallel versions. Turn on capabilities like multi-tenancy by
**marking** an entity (`ITenantScoped`), not by re-implementing them.

## Conventions

- **C#:** `PascalCase` types/members, `_camelCase` private fields, records for DTOs, manual mapping (no AutoMapper).
- **TS:** `camelCase` vars/functions, `PascalCase` components; file names `kebab-case`, components too (`data-grid.tsx`).
- **Permissions:** `feature.action` (lowercase, dot-separated; wildcards `feature.*`). One that acts on the
  whole app rather than one tenant's data (accounts, role definitions, app settings) gets `[HostPermission]`:
  with multi-tenancy on it applies only in the default tenant, so a customer tenant's Admin can't reach it.
- **Giving roles:** an endpoint where somebody gives a role or a permission asks `GrantGuard` first
  (`Features/Roles/GrantGuard.cs`), so nobody hands out more than they have. Assign with `ITenantRoleService`.
- **Enums on the wire:** strings, never integers — `[JsonConverter(typeof(JsonStringEnumConverter<TEnum>))]`
  on the enum declaration, then use the enum type in DTOs and requests.
- **Tests on the real engine:** the suite uses a temp SQLite file; `TEST_DATABASE=sqlserver` (LocalDB) or
  `TEST_DATABASE=postgres` + `TEST_DATABASE_SERVER=<connection string>` runs it on the database you deploy.
  Do that after changing queries or the model — SQLite hides collation, date and LINQ differences.
- **Anonymous endpoints** still run under a tenant (the request's, else the default) and the tenant filter
  scopes every query to it — so a public endpoint that reads tenant-scoped data must take its tenant
  explicitly (route or host). `AnonymousEndpointsTests` fails until a new public endpoint is reviewed.
- **Theming:** use logical CSS properties (`ms-`/`me-`/`ps-`/`pe-`) not `ml-`/`mr-` so RTL works.
- **Comments** explain *why*, not *what*.

## The UI/UX bar (non-negotiable)

Every feature ships with: a **loading state** (skeleton, not a spinner), an **empty state** (icon + headline +
action), an **error state** (plain language + retry), a **responsive mobile layout** (drawer nav, card lists,
≥44px targets), **dark-mode parity** (theme tokens, not hard-coded colors), and **keyboard access** (visible
focus, Escape/Enter). Build these into the components; if you can't cover all six, cut scope rather than ship thin.

## Don't

- ❌ MediatR/CQRS ceremony, AutoMapper, or a `Repository<T>` over EF — use `DbContext` directly.
- ❌ `useEffect` for data fetching — use TanStack Query (`useQuery`).
- ❌ Inlining a cache key — use the slice's `*Keys` factory, so a detail key can't drift from the one
  its page reads (a mismatch fails silently).
- ❌ Letting anything outlive the session. The query cache sits outside the component tree, so sign-in and
  sign-out both route through one choke point that wipes it (`useStartSession()` / `AuthService`'s
  `startSession()`) — otherwise the next person to sign in on that tab reads the previous user's data
  until a hard reload. Likewise, an app-wide singleton (Angular `providedIn: 'root'`) must read a
  permission through a `computed`, never a field set at construction.
- ❌ Driving a skeleton from `isFetching` — that's for a progress bar over content already on screen.
  Skeletons come from `isLoading`, wrapped in `useDelayedFlag()` / `delayedFlag()`.
- ❌ `localStorage` for auth tokens — cookies handle it.
- ❌ Editing `Program.cs` to wire a feature — discovery is reflection-based.

## See also

Deeper reference, all in this repo:

- **[docs/USER_GUIDE.md](docs/USER_GUIDE.md)** — feature-by-feature guide, plus how to run and configure.
- **[docs/RECIPES.md](docs/RECIPES.md)** — copy-pasteable how-tos (add a feature, list, setting, job, …).
- **[docs/CONVENTIONS.md](docs/CONVENTIONS.md)** — the one-screen conventions cheat-sheet.
- **[The online documentation](https://docs.netforge.ebenmonney.com/)** — the template's full docs, every feature marked Community or Pro.
