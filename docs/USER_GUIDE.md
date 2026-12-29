# User guide

What this app has, how to run and configure it, and what each part does. For step-by-step changes see [RECIPES.md](RECIPES.md), for the conventions on one screen [CONVENTIONS.md](CONVENTIONS.md), and for what an AI assistant or a new colleague has to know [../CLAUDE.md](../CLAUDE.md).

The [online documentation](https://docs.netforge.ebenmonney.com/) of the template has more on every topic.

---

## Quick start

### Prerequisites

| Tool | Version | Notes |
|---|---|---|
| .NET SDK | **10.0** | `dotnet --version` says 10.x |
| Node.js | **22.12** or newer | for the client |
| A certificate for HTTPS | | `dotnet dev-certs https --trust`, once |

Which database the project uses, and whether you have to start one first, is in the [README](../README.md).

### Run it (one command)

```bash
dotnet run --project NetForge.Server
```

The server starts the client too, and installs its packages the first time. The first start also creates the database, applies its migrations and adds an administrator.

| Surface | URL |
|---|---|
| **The app** | `https://localhost:3000` |
| API (backend) | `https://localhost:7000` |
| Interactive API docs (Scalar) | `https://localhost:7000/scalar` *(in development)* |

> First time only: if the browser warns about the certificate, run `dotnet dev-certs https --trust`
> and restart.

### Sign in

A pre-confirmed administrator is seeded in development:

| Email | Password |
|---|---|
| `admin@netforge.local` | `Admin123!$` |

> **Dev-only defaults.** These come from `appsettings.Development.json` (`Seed:Admin`). Production seeds
> an admin too, but only from an explicit `Seed:Admin:Email` / `Seed:Admin:Password` — the local defaults
> are never used on a non-Development deploy (see [All options](#all-options)).

The admin holds the built-in **Admin** role, which grants the `*` (all-permissions) wildcard — so you
can immediately explore every screen, including **Administration** (`/admin`).

---

## Configuration

All settings live in `NetForge.Server/appsettings.json`, with `appsettings.Development.json` overriding
for local runs and `appsettings.Production.json` (which Git ignores, or **environment variables**) for deploys. Anything
secret — passwords, client secrets, SMTP keys — belongs in environment variables in production and in
user-secrets while you develop (they're read in Development only), **never committed**.

### All options

| Key | Default | What it does |
|---|---|---|
| `ConnectionStrings:Default` | SQLite `App_Data/netforge.db` | EF Core connection string. Must match `Database:Provider`. |
| `Database:Provider` | `sqlite` | Active EF Core provider: `sqlite`, `postgres`, or `sqlserver`. See [The database](#the-database). |
| `App:ProductName` | the app's name | The name in emails and on the screen. |
| `App:ClientUrl` | (empty) | The app's public address, used for links in emails. **Set it in production.** Without it, the server sends emails with links only in Development, or when `AllowedHosts` names your hosts. Otherwise sign-up, password reset and invitations answer with an error (`APP_ADDRESS_MISSING`), and the log has a warning at startup. |
| `App:TrustedProxies` | (empty) | The proxies in front of the app, as addresses or networks (`10.0.0.5, 10.1.0.0/16`). The visitor's address and scheme are taken from them, which rate limits and logs rely on. A proxy on the same machine needs no entry. |
| `App:BrandColor` | chosen at the start | The buttons' colour in emails, as any CSS colour. |
| `Auth:Scheme` | `Cookie` | Not read by the server: sign-in is always by cookie. See [Cookie sign-in](#cookie-sign-in). |
| `Auth:RequireConfirmedEmail` | `true` | Require email confirmation before sign-in. |
| `Seed:Admin:{Email,Password}` | dev: local defaults | Initial administrator, seeded idempotently on boot. **Required in production** — an administrator with a known password is never created outside Development. Set via env vars. |
| `Seed:DemoData` | `false` | Example data outside Development, for a public demo. **Not for an app that people work with**: see [Example data](#example-data). Always on in Development. |
| `Email:FromName` | (empty) | Display name on the From header (falls back to the bare address). |
| `Email:FromAddress` | (empty) | Sender address. Set this **and** `Email:Smtp:Host` to switch from console logging to real SMTP. |
| `Email:Smtp:Host` | (empty) | SMTP relay host (e.g. `smtp-relay.brevo.com`). |
| `Email:Smtp:Port` | `587` | SMTP port. |
| `Email:Smtp:Username` / `:Password` | (empty) | SMTP credentials (keep the password in env vars, or user-secrets in Development). |
| `Email:Smtp:UseStartTls` | `true` | STARTTLS on a submission port (587). `false` = implicit TLS (465). |
| `Serilog:*` | Information | Logging levels (standard Serilog config). |
| `AllowedHosts` | `*` | Host filtering: the names the app answers to, separated by `;`. |

### The database

The model works on SQLite, PostgreSQL and SQL Server. The project was created for one of them, and `Database:Provider` with `ConnectionStrings:Default` say which and where.

| Provider | Good for | Notes |
|---|---|---|
| **SQLite** | Development, and small apps on one server | A file, nothing to install. One writer at a time |
| **PostgreSQL** | Production | `docker compose up -d` starts one for development, if the project was created for it |
| **SQL Server** | Production on Microsoft's stack | The same |

**Migrations** are applied when the app starts. The project came with one, `InitialCreate`, for its provider and with exactly its tables. After every change of the model, add yours with `dotnet ef migrations add <Name> --project NetForge.Server`, and commit it.

**The app waits for its database.** If PostgreSQL or SQL Server is still starting when the app starts, or drops the
connection, it tries again for about 45 seconds. After that it starts anyway, logs "Database initialization
(migrate + seed) failed", and answers `/health/ready` with 503. Restart it once the database is up.

**After a forgotten migration, nothing is applied.** If an entity changed and no migration covers it, EF Core
refuses to migrate. The app still starts, logs "Database initialization (migrate + seed) failed" with EF's
"pending changes" error, and whatever needs the new schema fails (on an empty database that is everything,
and `/health/ready` answers 503). `dotnet ef migrations add <Name>` fixes it and shows what changed. Since the shipped migration matches the model
exactly, your first migration holds only your own change.

**Schemas (Postgres / SQL Server).** The app's tables sit in the default schema (`dbo` / `public`) and
background jobs keep their own `hangfire` schema, so hand-written SQL needs no prefix. For a schema of the
app's own, see *Give the app's tables their own schema* in [RECIPES.md](RECIPES.md).

**Switching provider later.** The project has code for the provider it was created with, plus SQLite, so
changing `Database:Provider` alone isn't enough: any other value falls back to SQLite. Add the new provider's
EF package (`Npgsql.EntityFrameworkCore.PostgreSQL` or `Microsoft.EntityFrameworkCore.SqlServer`) and its case
in the `Database:Provider` switch in `Program.cs`, do the same for the job store in
`Platform/DependencyInjection.cs` if there are background jobs, and replace the migrations. Every step, with
the code, is in the [online documentation](https://docs.netforge.ebenmonney.com/), under **Databases**. A provider
with code but no migrations does run — the schema is built from the model on first boot, with a warning —
but that schema can't evolve.

**Testing on your engine.** The integration suite runs on a throwaway SQLite file by default; set
`TEST_DATABASE=sqlserver` (LocalDB unless `TEST_DATABASE_SERVER` names another server) or
`TEST_DATABASE=postgres` with `TEST_DATABASE_SERVER="Host=…;Username=…;Password=…"` to run the same suite
on the engine you deploy — collation, date/decimal storage and LINQ translation all differ from SQLite.
Each fixture creates and drops its own `test_…` database, and on the shipped provider the run also proves
the migrations apply and cover the model.

### Email

By default (no `Email:Smtp:Host` / `Email:FromAddress`) the app writes its emails to the console: every
message it would send (confirmation links, password resets, invitations) is written to the **server
log** — watch the `dotnet run` output to grab links during local testing.

Set `Email:FromAddress` **and** `Email:Smtp:Host` to send for real over SMTP (MailKit). Works with any
relay — **Brevo** (`smtp-relay.brevo.com:587`, STARTTLS), SendGrid, Mailgun, Gmail, or your own server.
Keep the SMTP password in environment variables, or user-secrets while you develop. Account and invitation
emails share one branded, table-based template (the accent comes from `App:BrandColor`).

### Example data

In **Development** a new database gets enough content for every screen to have something to show:

- **About 420 people**, who signed up over the last 120 days. They all sign in with `Demo123!$`.
- **Three more roles**, Manager, Analyst and Support, each with permissions that fit the name.

It's added once, to empty tables only, so your own data isn't touched. Delete the database to get it again.

> **Never set `Seed:DemoData` on a server that people work on.** The example's people share one password, which is in the source of every project made from this template, and some of them are administrators.

### Before you go live

- Set `Seed:Admin:Email` + `Seed:Admin:Password` (**required** — no admin is seeded otherwise).
- Set `Database:Provider` + `ConnectionStrings:Default` for your database.
- Configure `Email:*` so confirmation / reset emails actually send.
- Set `App:ClientUrl` to the app's public address. Links in emails start with it, and without it sign-up,
  password reset and invitations answer with an error.
- Behind a proxy on another machine, name it in `App:TrustedProxies`.

---

## Authentication

### Register & confirm email
`/register` creates an account and sends a confirmation link (in dev: to the server log). Until the
address is confirmed, sign-in is blocked (when `RequireConfirmedEmail` is on). A "resend confirmation"
path is included. Account enumeration is avoided: registering, signing in and asking for a link answer the same
whether or not the address has an account, and emails go out after the answer. Registering with an address that
has an account emails its owner instead.

New sign-ups are granted a **default role** so their first sign-in lands on a usable app instead of an
empty shell. The role is the `Account.DefaultRole` setting (in **Admin → Settings → Account**), which
defaults to **Member**, a normal role you can edit.
Tune what every new user can do by editing Member's permissions in
**Admin → Roles**, point the setting at a different role, or blank it to grant nothing.

Registration can be turned off with the `Account.AllowRegistration` setting.

### Sign in / out
`/login` with email + password, optional **Remember me** (persistent vs session cookie). Failed
attempts count toward lockout (5 attempts → 15-minute lockout). The message after a failed attempt is the same for
a wrong password, an unknown address and a locked account; administrators see the lock in **Users**.

### Forgot / reset / change password
`/forgot-password` emails a reset link; `/reset-password` completes it. Signed-in users change their
password in their **Profile**. That signs them out everywhere else within a minute.

### Cookie sign-in
Sign-in is a hardened **cookie** (HttpOnly, `SameSite=Lax`, `Secure`; API endpoints return `401/403`
rather than redirecting). There is no bearer mode to switch on: nothing reads `Auth:Scheme`, and no
endpoint issues a token. For a caller that isn't a browser, add the token endpoints yourself, and never
keep a token in `localStorage`/`sessionStorage`.

---

## Your account (self-service profile)

`/profile` is a complete self-service surface:

- **Profile** — display name and verified-email indicator.
- **Preferences** — language and timezone, saved to your account so they follow you across devices
  (the language also changes at once).
- **Password** — change password inline.

---

## Authorization (roles & permissions)

A first-class permission system with a **wildcard policy provider** — administered entirely from the
**Administration** area (`/admin`), reachable from the user menu when you have access.

### How it works
- **Permissions** are dotted strings (`users.read`, `roles.update`) declared in code by each feature.
- A **catalog** is auto-aggregated at startup from those declarations — no central registry to edit.
- **Roles** bundle permissions. **Users** get roles. Effective permissions = the union across roles.
- **Wildcards** expand: a role granted `users.*` covers every `users.x`; `*` (the built-in **Admin**
  role) grants everything, including permissions added by features that don't exist yet.
- Permissions ride in the auth cookie and refresh on the 1-minute validation interval, so changing a
  role updates its members' access within ~1 minute (or immediately on their next sign-in).

### Administration UI
| Page | What you can do |
|---|---|
| **Users** (`/admin/users`) | Search people, with their roles and status. **Add** somebody, with an email to set a password or with a temporary one. **Edit** name, email and roles. **Mark an email as verified**, or send the confirmation again. **Send a link to reset the password**, which signs the person out; you never see the password. Lock, unlock, delete. |
| **Roles** (`/admin/roles`) | Create/edit roles with a grouped permission picker (per-feature select-all); delete. The built-in **Admin** role is read-only. |
| **Permissions** (`/admin/permissions`) | Browse the full catalog, grouped by feature, with descriptions. Read-only — it's generated from the code. |

### Safety rails
- The built-in **Admin** role can't be renamed or deleted.
- You can't lock, delete, or change the roles of **your own** account (no self-lockout).
- You can't give more than you have: roles and permissions that go beyond your own are greyed out, on every
  screen that hands them out. What the default role holds can be given by anyone who may edit users.
- The UI only offers actions you're permitted to take — but the **API enforces every check
  regardless** (a hidden button is convenience, not a security boundary). Unauthenticated calls get
  `401`; authenticated-but-unauthorized calls get `403`.

### Granting access (typical flow)
1. Open **Administration → Roles → New role**, name it, tick the permissions (or a whole feature
   group), and save.
2. Open **Administration → Users**, find the user, **Edit roles**, assign the new role.
3. They get the access on their next sign-in (or within ~1 minute).

---

## What developers build on

| What | How it works |
|---|---|
| **Errors** | Every failure is RFC 7807 JSON with a `traceId`. The screen shows plain words, with the trace in a part that folds out. |
| **Validation** | FluentValidation checks every request, and messages appear beside their fields. |
| **Settings** | A value can differ per user, per tenant and for the app. Features declare theirs, and the app's are edited at `/admin/settings`. |
| **Lists** | `PagedRequest` and `PagedResult`, with filters such as `?price=gte:10&status=in:a,b&sort=name:asc`. |
| **Caching** | In memory, and cleared by tag. |
| **Email** | Written to the console until SMTP is set. |

---

## The app experience

### Navigation & shell
A responsive app shell wraps every screen: a **collapsible sidebar** on desktop (toggle it to a slim
**icon rail** from the top bar — your choice is remembered; it becomes a **drawer** on mobile) and a top
bar. The navigation is **permission-aware** — you only see the entries you can open — and grouped
sections (e.g. **Administration**) **collapse** to tidy the rail, each remembering its open/closed state.
A **skip-to-content** link and keyboard focus styles support keyboard-only use.

### Theming
**Light / dark / system**, toggled from the top bar; every screen is verified for parity in both
themes, and `color-scheme` keeps native controls (selects, scrollbars) on-theme. Brand colors are CSS
variables, so changing the look is a matter of a few values.

### Languages & RTL
The UI ships in **six languages** — English, Spanish, French, German, Arabic, and Chinese — switchable
from the top bar or your profile preferences. **Arabic mirrors the entire layout right-to-left**
automatically (logical CSS properties throughout). Your language is saved to your account and follows
you across devices. *Add a language* in [RECIPES.md](RECIPES.md) says how to add one.

### Data tables, forms & files
Every list in the app is a **DataGrid**: sortable column headers, instant (case-insensitive) search,
per-column show/hide, **multi-select filters** (pick several values at once), page-size + pagination,
**row selection with bulk actions**, and **saved views** (your filter/sort combinations, remembered per
device). The current page, sort, search, and filters live in the **URL**, so a list is **bookmarkable
and shareable** — copy the link and it reopens to exactly the same view. On a phone the table folds into
cards.


**For developers:** a list is `useDataGrid({ endpoint })` with `<DataGrid columns={…} />`, for any endpoint that returns
`PagedResult<T>`. A form is `<Field>` with `useSubmitForm`, which takes care of validation, messages and the server's errors.

### And also

- **System health** — `/admin/health`, with the `health.read` permission, shows whether the database and the other parts
  work. Without signing in, `/health/live` says that the app runs and `/health/ready` that it can do its work, for a load
  balancer or a host that restarts apps.
- **Limits on guessing** — signing in, signing up and resetting a password are limited per address. Beyond the limit the
  answer is "too many requests", with the time to wait.

---

## Developer workflows

| Task | How |
|---|---|
| **Run everything** | `dotnet run --project NetForge.Server` (auto-starts the client). |
| **Run the tests** | `dotnet test NetForge.slnx` (unit + integration). Unit only: `dotnet test tests/Tests.Unit`. |
| **Migrations** | Auto-applied on dev boot. Add one: `dotnet ef migrations add <Name> --project NetForge.Server`. |
| **Browse/test the API** | `https://localhost:7000/scalar`. |
| **Add a feature / permission / setting / job** | Copy the `_Template` slice and follow the long-form how-tos in [RECIPES.md](RECIPES.md) (quick version in [../CLAUDE.md](../CLAUDE.md); one-screen cheat-sheet in [CONVENTIONS.md](CONVENTIONS.md)). |
| **Change the database** | See *Switching provider later* under [The database](#the-database). |

---

## Learn more

- **[RECIPES.md](RECIPES.md)** — copy-pasteable how-tos for extending the app (add a feature, widget, webhook, language, …).
- **[CONVENTIONS.md](CONVENTIONS.md)** — the one-screen conventions cheat-sheet.
- **[../CLAUDE.md](../CLAUDE.md)** — the canonical agent/contributor guide (architecture, conventions, what to do).
- **[The online documentation](https://docs.netforge.ebenmonney.com/)** — the template's own, with more on every topic.
