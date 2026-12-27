using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using NetForge.Tests.Integration.Fixtures;
using Shouldly;

namespace NetForge.Tests.Integration.Platform;

[Collection(IntegrationCollection.Name)]
public sealed class DatabaseHealthTests(CustomWebApplicationFactory factory)
{
    // On an engine without migrations of its own (TEST_DATABASE), the schema comes from the model and none is missing.
    [Fact]
    public async Task A_database_that_is_up_to_date_is_healthy_however_it_was_built()
    {
        var report = await factory.Services.GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(check => check.Name == "database", TestContext.Current.CancellationToken);

        var database = report.Entries["database"];
        database.Status.ShouldBe(HealthStatus.Healthy, database.Description);
        database.Data["pendingMigrations"].ShouldBe(0);
    }
}
