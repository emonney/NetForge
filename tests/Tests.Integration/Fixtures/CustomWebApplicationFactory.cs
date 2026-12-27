using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NetForge.Server.Data;
using NetForge.Server.Data.Migrations;
using Serilog.Core;
using Serilog.Events;

namespace NetForge.Tests.Integration.Fixtures;

/// <summary>
/// Boots the real application pipeline in-memory (every slice, filter, the global ProblemDetails
/// handler, authorization) against a throwaway database, so a test exercises an endpoint exactly as
/// production would. Two deliberate swaps: the database is a <see cref="TestDatabase"/> — a SQLite temp
/// file by default (a real file, not shared-cache in-memory, so the background audit writer's own
/// connection can write concurrently), or the engine <c>TEST_DATABASE</c> names — and authentication runs
/// through <see cref="TestAuthHandler"/> instead of cookies.
///
/// Program.cs migrates and seeds on boot in every environment; "Testing" (not Development) just skips the
/// dev demo data. On the provider the project ships migrations for, <see cref="InitializeAsync"/> then
/// refuses to start if any migration is still pending — a boot failure would otherwise be logged and
/// papered over — and its failure carries what the app logged while booting. Shared across the integration
/// suite via a collection fixture.
/// </summary>
public sealed class CustomWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string LoginEmail = "integration-admin@netforge.test";
    public const string LoginPassword = "IntegrationP@ss1";

    /// <summary>The app's public address, as a deployed app has it configured. Links in emails start with it.</summary>
    public const string ClientUrl = "https://app.netforge.test";

    private readonly TestDatabase _database = new();
    private readonly string _hangfirePath = Path.Combine(Path.GetTempPath(), $"netforge-test-hangfire-{Guid.NewGuid():N}.db");
    private readonly AppErrors _appErrors = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // On SQLite, keep Hangfire's own store out of the repo working tree. A server provider's store shares
        // the test database (its own schema) and is dropped with it.
        if (TestDatabase.Provider == "sqlite")
            builder.UseSetting("ConnectionStrings:Hangfire", _hangfirePath);

        /*
         * Point the app's OWN provider switch at the throwaway file rather than re-registering
         * AppDbContext here. Re-registering only replaced the options descriptor, which leaves the
         * original provider's services in the container — and EF refuses two providers at once, so
         * every --database postgres/sqlserver scaffold's integration suite failed to run at all
         * ("Only a single database provider can be registered"). Going through configuration also
         * keeps Program.cs's interceptors, one of which (TenantInterceptor) the old swap dropped.
         */
        builder.UseSetting("Database:Provider", TestDatabase.Provider);
        builder.UseSetting("ConnectionStrings:Default", _database.ConnectionString);
        builder.UseSetting("App:ClientUrl", ClientUrl);

        builder.ConfigureTestServices(services =>
        {
            // Program.cs logs a failed migrate + seed and boots on, to a console the test output never shows,
            // so a failed initialization couldn't say why. Its logger takes sinks from DI (ReadFrom.Services).
            services.AddSingleton<ILogEventSink>(_appErrors);

            // Make the header-driven test scheme the default authenticator/challenger. AddIdentity pins
            // DefaultAuthenticate/Challenge to the cookie scheme explicitly, so overriding DefaultScheme
            // alone isn't enough — all three must point at "Test". The cookie scheme stays registered
            // (SignInManager signs into it directly), so the real login endpoint keeps working.
            services.AddAuthentication(options =>
            {
                options.DefaultScheme = TestAuthHandler.SchemeName;
                options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
            }).AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
        });
    }

    /// <summary>An <see cref="HttpClient"/> whose requests authenticate as <paramref name="userId"/> with
    /// the given permission claims (none ⇒ authenticated but unauthorized).</summary>
    public HttpClient CreateAuthenticatedClient(string userId = "test-user", params string[] permissions)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, userId);
        if (permissions.Length > 0)
            client.DefaultRequestHeaders.Add(TestAuthHandler.PermissionsHeader, string.Join(',', permissions));
        return client;
    }


    public async ValueTask InitializeAsync()
    {
        try
        {
            await InitializeHostAsync();
        }
        catch (Exception ex) when (!_appErrors.IsEmpty)
        {
            throw new InvalidOperationException(
                $"The test host didn't initialize. While booting, the app logged:{Environment.NewLine}{_appErrors}", ex);
        }
    }

    private async Task InitializeHostAsync()
    {
        using var scope = Services.CreateScope();
        var sp = scope.ServiceProvider;

        var db = sp.GetRequiredService<AppDbContext>();
        if (db.Database.ProviderName == ShippedMigrations.ProviderName)
        {
            var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
            if (pending.Count > 0)
                throw new InvalidOperationException(
                    $"Boot left {pending.Count} migration(s) unapplied ({string.Join(", ", pending)}).");
        }
        else
        {
            await db.Database.EnsureCreatedAsync(); // no migrations for this provider: the model it is
        }


        // A confirmed user for the real login-flow test.
        var users = sp.GetRequiredService<UserManager<AppUser>>();
        if (await users.FindByEmailAsync(LoginEmail) is null)
        {
            var user = new AppUser { UserName = LoginEmail, Email = LoginEmail, EmailConfirmed = true };
            var result = await users.CreateAsync(user, LoginPassword);
            if (!result.Succeeded)
                throw new InvalidOperationException("Seed user creation failed: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        _database.Dispose();
        TryDelete(_hangfirePath);

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { /* a background writer may still hold it; the OS reaps temp files */ }
        }
    }

    /// <summary>The app's Error-and-above log events, each rendered with its exception.</summary>
    private sealed class AppErrors : ILogEventSink
    {
        private readonly ConcurrentQueue<string> _entries = new();

        public bool IsEmpty => _entries.IsEmpty;

        public void Emit(LogEvent logEvent)
        {
            if (logEvent.Level < LogEventLevel.Error) return;
            _entries.Enqueue(logEvent.Exception is null
                ? logEvent.RenderMessage()
                : $"{logEvent.RenderMessage()}{Environment.NewLine}{logEvent.Exception}");
        }

        public override string ToString() => string.Join(Environment.NewLine + Environment.NewLine, _entries);
    }
}
