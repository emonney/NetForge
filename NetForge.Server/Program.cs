using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;
using NetForge.Server.Data;
using NetForge.Server.Data.Seed;
using NetForge.Server.Features.Auth;
using NetForge.Server.Platform;
using NetForge.Server.Platform.Errors;
using NetForge.Server.Platform.Features;
using NetForge.Server.Platform.Health;
using NetForge.Server.Platform.MultiTenancy;
using NetForge.Server.Platform.Security;
using Scalar.AspNetCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, configuration) => configuration
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console());

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddPlatform(builder.Configuration);

builder.Services.AddDbContext<AppDbContext>((serviceProvider, options) =>
{
    var connectionString = builder.Configuration.GetConnectionString("Default");
    // The active provider is config-driven (Database:Provider) so one build runs on any of the three, and a
    // dev/prod split is just a different value per environment. SQLite is the default. The model itself is
    // provider-agnostic — the SQLite-only value converters in AppDbContext are gated on Database.IsSqlite().
    // The server providers retry transient failures (a failover, a dropped pooled connection, a throttled
    // cloud tier): standard for any hosted database, and safe here because TransactionFilter opens its
    // transaction inside the execution strategy. Code that opens a transaction of its own must do the same.
    switch ((builder.Configuration["Database:Provider"] ?? "sqlite").Trim().ToLowerInvariant())
    {
        default:
            options.UseSqlite(connectionString);
            break;
    }
    options.ConfigureWarnings(w => w
        // The model scan deliberately excludes _Template, so until the first real slice
        // lands it legitimately finds zero configs — silence that benign startup warning.
        .Ignore(CoreEventId.NoEntityTypeConfigurationsWarning));
    // Tenant interceptor stamps the active tenant onto new ITenantScoped rows; resolved per scope. Core
    // (single-tenant mode stamps "default").
    options.AddInterceptors(serviceProvider.GetRequiredService<TenantInterceptor>());
});

// SQLite creates the file but not its parent directory.
Directory.CreateDirectory(Path.Combine(builder.Environment.ContentRootPath, "App_Data"));

var app = builder.Build();

// Initialize the database on boot in every environment: apply pending migrations and seed the superadmin
// role + a sign-in-ready admin (idempotent; credentials from "Seed:Admin:*", required in production). A server
// that isn't there yet is tried again, but not for long, since IIS gives an app two minutes to start; after that
// the error is logged and the app runs on degraded rather than crash. Demo content (the
// extra demo users + the Sales sample data) is opt-in: always in Development, or anywhere "Seed:DemoData" is
// true (e.g. the public demo site).
try
{
    await DatabaseSeeder.WithRetriesAsync(app.Services, patience: TimeSpan.FromSeconds(45), async services =>
    {
        // Migrate + seed via the shared seeder (Data/Seed/DatabaseSeeder) so app boot and the demo factory-reset
        // stay in lockstep. Add migrations for a server provider with `dotnet ef migrations add` when you want
        // versioned schema there — see the database notes in USER_GUIDE.
        await DatabaseSeeder.SeedAsync(services, app.Configuration, app.Environment);
    });
}
catch (Exception ex)
{
    app.Logger.LogError(ex, "Database initialization (migrate + seed) failed; the app may be degraded.");
}

// Links in emails need this app's public address, and only configuration knows it for certain (see AuthUrls).
if (!AuthUrls.CanLinkFromEmails(app.Services.GetRequiredService<IOptions<AppOptions>>().Value, app.Configuration, app.Environment))
    app.Logger.LogWarning(
        "App:ClientUrl is not set, so this app sends no emails with links: sign-up, password reset and invitations answer with an error. Set it to this app's public address, e.g. https://app.example.com.");

// First of all, so everything below sees the visitor's own address and scheme, not the proxy's.
app.UseTrustedProxies();

app.UseSecurityHeaders();
if (!app.Environment.IsDevelopment())
    app.UseHsts();

// Outside the exception handler, so it logs the status the client got (a 404, a 401) and not the exception behind it.
app.UseSerilogRequestLogging();

// Translate exceptions to ProblemDetails before anything else can swallow them.
app.UseExceptionHandler();


app.MapStaticAssets();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(); // interactive API docs at /scalar
}

app.UseHttpsRedirection();

app.UseAuthentication();
// Shed floods using the now-known identity (per-user partitioning), before tenant resolution + handlers.
app.UseRateLimiter();
app.UseAuthorization();

app.MapAllFeatures();

// Anonymous ops probes for orchestrators / load balancers (the rich dashboard report is a feature slice).
app.MapPlatformHealthChecks();


// An address below /api that doesn't exist is an error the caller can read, whatever the method.
app.Use((context, next) => context.GetEndpoint() is null && context.Request.Path.StartsWithSegments("/api")
    ? throw new NotFoundException("This address doesn't exist.")
    : next(context));

// Every other address without an endpoint is the client's, and gets its start page. MapFallbackToFile isn't used
// because it's a route: it would answer below /api too, with the page itself or with a 405.
app.UseWhen(
    context => context.GetEndpoint() is null && !Path.HasExtension(context.Request.Path)
        && (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)),
    client =>
    {
        client.Use((context, next) =>
        {
            context.Request.Path = "/index.html";
            return next(context);
        });
        client.UseStaticFiles();
    });

app.Run();

// Top-level statements compile into an internal Program class; this makes it public so the
// integration test project can target WebApplicationFactory<Program>. No other purpose.
public partial class Program;
