using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using NetForge.Tests.Integration.Fixtures;
using Shouldly;

namespace NetForge.Tests.Integration.Platform;

[Collection(IntegrationCollection.Name)]
public sealed class SecurityHeadersTests(CustomWebApplicationFactory factory)
{
    [Theory]
    [InlineData("/health/live", HttpStatusCode.OK)]
    [InlineData("/api/users/nobody", HttpStatusCode.NotFound)] // written by the exception handler, which clears the headers
    public async Task Every_response_carries_them(string path, HttpStatusCode status)
    {
        var response = await factory.CreateAuthenticatedClient(permissions: "*").GetAsync(path, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(status);
        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        response.Headers.GetValues("Referrer-Policy").ShouldBe(["strict-origin-when-cross-origin"]);
        response.Headers.GetValues("Content-Security-Policy").Single().ShouldContain("frame-ancestors 'self'");
    }

    [Fact]
    public async Task Browsers_are_told_to_stay_on_https()
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://app.netforge.test/") });

        var response = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        response.Headers.Contains("Strict-Transport-Security").ShouldBeTrue();
    }
}
