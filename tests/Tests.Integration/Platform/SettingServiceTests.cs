using Microsoft.Extensions.DependencyInjection;
using NetForge.Server.Platform.Settings;
using NetForge.Tests.Integration.Fixtures;
using Shouldly;

namespace NetForge.Tests.Integration.Platform;

[Collection(IntegrationCollection.Name)]
public sealed class SettingServiceTests(CustomWebApplicationFactory factory)
{
    [Theory]
    [InlineData(SettingScope.User, null)]
    [InlineData(SettingScope.User, "")]
    [InlineData(SettingScope.Tenant, null)]
    public async Task A_value_for_somebody_needs_to_say_for_whom(SettingScope scope, string? scopeId)
    {
        using var services = factory.Services.CreateScope();
        var settings = services.ServiceProvider.GetRequiredService<ISettingService>();

        (await Should.ThrowAsync<ArgumentException>(() =>
                settings.SetAsync("Tests.Colour", "blue", scope, scopeId, TestContext.Current.CancellationToken)))
            .ParamName.ShouldBe("scopeId");
        (await settings.GetAsync<string>("Tests.Colour", TestContext.Current.CancellationToken)).ShouldBeNull();
    }
}
