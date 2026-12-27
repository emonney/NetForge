using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using NetForge.Server.Features.Auth;
using NetForge.Tests.Integration.Fixtures;
using Serilog.Events;
using Shouldly;

namespace NetForge.Tests.Integration.Platform;

/// <summary>What an operator reads in the log.</summary>
[Collection(IntegrationCollection.Name)]
public sealed class LoggingTests(CustomWebApplicationFactory factory)
{
    [Fact]
    public async Task The_request_log_shows_the_status_the_client_got()
    {
        var log = new LogCapture();
        await using var host = factory.WithWebHostBuilder(log.AddTo);

        var response = await host.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest(CustomWebApplicationFactory.LoginEmail, "definitely-not-the-password"));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var request = log.Events.Single(e => e.Properties.TryGetValue("RequestPath", out var path)
            && path.ToString().Contains("/api/auth/login") && e.Properties.ContainsKey("StatusCode"));
        request.Properties["StatusCode"].ToString().ShouldBe("401");
        request.Level.ShouldBe(LogEventLevel.Information);
        request.Exception.ShouldBeNull();
    }

    [Theory]
    [InlineData("", "*", 1)]
    [InlineData("", "app.example.com", 0)] // then it's the address people come in on
    [InlineData("https://app.example.com", "*", 0)]
    public async Task Starting_without_a_public_address_warns_once(string clientUrl, string allowedHosts, int warnings)
    {
        var log = new LogCapture();
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("App:ClientUrl", clientUrl);
            builder.UseSetting("AllowedHosts", allowedHosts);
            log.AddTo(builder);
        });
        using var client = host.CreateClient();

        log.Events.Count(e => e.Level == LogEventLevel.Warning && e.MessageTemplate.Text.Contains("App:ClientUrl"))
            .ShouldBe(warnings);
    }
}
