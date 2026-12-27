using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NetForge.Tests.Integration.Fixtures;
using Shouldly;

namespace NetForge.Tests.Integration.Platform;

/// <summary>Whose word counts about where a visitor comes from. The rate limit on signing in goes by that address.</summary>
[Collection(IntegrationCollection.Name)]
public sealed class TrustedProxiesTests(CustomWebApplicationFactory factory)
{
    private const string Proxy = "10.20.0.5";

    [Theory]
    [InlineData("127.0.0.1", null)]            // on this machine, no setting needed
    [InlineData(Proxy, Proxy)]
    [InlineData(Proxy, "192.0.2.1, 10.20.0.0/16")]
    public async Task Behind_a_trusted_proxy_each_visitor_has_a_limit_of_their_own(string connectsFrom, string? trusted)
    {
        await using var host = Host(connectsFrom, trusted);
        var client = host.CreateClient();

        await UseUpAsync(client, "203.0.113.1");

        (await SignInAsync(client, "203.0.113.1")).ShouldBe(HttpStatusCode.TooManyRequests);
        (await SignInAsync(client, "203.0.113.2")).ShouldNotBe(HttpStatusCode.TooManyRequests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("10.99.0.0/16")]
    public async Task An_address_sent_by_anyone_else_changes_nothing(string? trusted)
    {
        await using var host = Host("198.51.100.7", trusted);
        var client = host.CreateClient();

        await UseUpAsync(client, "203.0.113.1");

        (await SignInAsync(client, "203.0.113.2")).ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Theory]
    [InlineData(Proxy)]
    [InlineData("127.0.0.1")] // a CDN in front of a proxy on this machine
    public async Task What_the_visitor_put_in_front_of_the_proxys_word_is_ignored(string connectsFrom)
    {
        await using var host = Host(connectsFrom, "10.20.0.0/16");
        var client = host.CreateClient();

        // The first entry is the visitor's own invention; then two proxies, each adding who it was called by.
        await UseUpAsync(client, "203.0.113.50, 203.0.113.1, 10.20.0.9");

        (await SignInAsync(client, "203.0.113.51, 203.0.113.1, 10.20.0.9")).ShouldBe(HttpStatusCode.TooManyRequests);
        (await SignInAsync(client, "203.0.113.2, 10.20.0.9")).ShouldNotBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task A_proxy_that_is_neither_an_address_nor_a_network_stops_the_start()
    {
        await using var host = Host("127.0.0.1", "10.0.0.5, my-proxy");

        Should.Throw<Exception>(() => host.CreateClient()).ToString().ShouldContain("App:TrustedProxies has 'my-proxy'");
    }

    private WebApplicationFactory<Program> Host(string connectsFrom, string? trusted) =>
        factory.WithWebHostBuilder(builder =>
        {
            if (trusted is not null) builder.UseSetting("App:TrustedProxies", trusted);
            builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(new Connection(connectsFrom)));
        });

    private static async Task UseUpAsync(HttpClient client, string forwardedFor)
    {
        for (var sent = 0; sent < 10; sent++)
            (await SignInAsync(client, forwardedFor)).ShouldNotBe(HttpStatusCode.TooManyRequests);
    }

    private static async Task<HttpStatusCode> SignInAsync(HttpClient client, string forwardedFor)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login") { Content = JsonContent.Create(new { }) };
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return (await client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode;
    }

    // The in-memory test server has no connection, and with it no address to come from.
    private sealed class Connection(string from) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((http, following) =>
            {
                http.Connection.RemoteIpAddress = IPAddress.Parse(from);
                return following(http);
            });
            next(app);
        };
    }
}
